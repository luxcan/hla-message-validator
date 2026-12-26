// The listeners' side of the line protocol in ListenerProtocol.cs: a verb and its fields,
// separated by tabs, UTF-8, with backslash, tab and line breaks escaped.

#ifndef LISTENER_IO_H
#define LISTENER_IO_H

#include <winsock2.h>
#include <windows.h>
#include <io.h>
#include <fcntl.h>

#include <chrono>
#include <cstdio>
#include <deque>
#include <iostream>
#include <mutex>
#include <stdexcept>
#include <string>
#include <thread>
#include <vector>

namespace listener {

typedef std::vector<std::string> Fields;

inline std::string toUtf8(const std::wstring& text)
{
    if (text.empty()) return std::string();
    int size = WideCharToMultiByte(CP_UTF8, 0, text.data(), (int)text.size(), 0, 0, 0, 0);
    std::string result(size, '\0');
    WideCharToMultiByte(CP_UTF8, 0, text.data(), (int)text.size(), &result[0], size, 0, 0);
    return result;
}

inline std::wstring toWide(const std::string& text)
{
    if (text.empty()) return std::wstring();
    int size = MultiByteToWideChar(CP_UTF8, 0, text.data(), (int)text.size(), 0, 0);
    std::wstring result(size, L'\0');
    MultiByteToWideChar(CP_UTF8, 0, text.data(), (int)text.size(), &result[0], size);
    return result;
}

inline std::string toHex(const void* data, size_t size)
{
    static const char digits[] = "0123456789abcdef";
    const unsigned char* bytes = static_cast<const unsigned char*>(data);
    std::string result;
    result.reserve(size * 2);
    for (size_t i = 0; i < size; ++i) {
        result += digits[bytes[i] >> 4];
        result += digits[bytes[i] & 0xF];
    }
    return result;
}

inline std::string escape(const std::string& field)
{
    std::string result;
    result.reserve(field.size());
    for (size_t i = 0; i < field.size(); ++i) {
        switch (field[i]) {
            case '\\': result += "\\\\"; break;
            case '\t': result += "\\t"; break;
            case '\r': result += "\\r"; break;
            case '\n': result += "\\n"; break;
            default: result += field[i];
        }
    }
    return result;
}

inline Fields split(const std::string& line)
{
    Fields fields(1);
    for (size_t i = 0; i < line.size(); ++i) {
        if (line[i] == '\t') {
            fields.push_back(std::string());
        } else if (line[i] == '\\' && i + 1 < line.size()) {
            char next = line[++i];
            fields.back() += next == 't' ? '\t' : next == 'r' ? '\r' : next == 'n' ? '\n' : next;
        } else if (line[i] != '\r') {
            fields.back() += line[i];
        }
    }
    return fields;
}

// Owns the pipe to the app. The RTI prints to stdout, so the pipe is moved to a private handle and
// stdout is pointed at stderr: RTI text can then never land in the middle of a protocol line.
class Output {
public:
    Output() : m_file(0)
    {
        int pipe = _dup(_fileno(stdout));
        _dup2(_fileno(stderr), _fileno(stdout));
        _setmode(pipe, _O_BINARY);
        m_file = _fdopen(pipe, "wb");
        if (!m_file) throw std::runtime_error("The output pipe could not be opened.");
    }

    void write(const Fields& fields)
    {
        for (size_t i = 0; i < fields.size(); ++i) {
            if (i > 0) std::fputc('\t', m_file);
            const std::string field = escape(fields[i]);
            std::fwrite(field.data(), 1, field.size(), m_file);
        }
        std::fputc('\n', m_file);
    }

    void write(const char* verb) { write(Fields(1, verb)); }

    void write(const char* verb, const std::string& text)
    {
        Fields fields(1, verb);
        fields.push_back(text);
        write(fields);
    }

    // The federation's FOM has no such class, or no such member when member is not empty.
    void writeAbsent(const std::string& kind, const std::string& className, const std::string& member)
    {
        Fields fields(1, "ABSENT");
        fields.push_back(kind);
        fields.push_back(className);
        fields.push_back(member);
        write(fields);
    }

    void flush() { std::fflush(m_file); }

private:
    std::FILE* m_file;
};

// Reads commands on a worker thread, so that the main thread can keep serving the RTI.
class Input {
public:
    void start() { std::thread(&Input::readAll, this).detach(); }

    bool next(Fields& command)
    {
        std::lock_guard<std::mutex> lock(m_lock);
        if (m_commands.empty()) return false;
        command.swap(m_commands.front());
        m_commands.pop_front();
        return true;
    }

private:
    void readAll()
    {
        std::string line;
        while (std::getline(std::cin, line)) add(split(line));
        // The app has gone, so leave the federation rather than listen to it for nobody.
        add(Fields(1, "QUIT"));
    }

    void add(Fields command)
    {
        std::lock_guard<std::mutex> lock(m_lock);
        m_commands.push_back(Fields());
        m_commands.back().swap(command);
    }

    std::mutex m_lock;
    std::deque<Fields> m_commands;
};

// What each listener does with its own RTI API. Failures are thrown as std::runtime_error.
class Federate {
public:
    virtual void join(const Fields& command) = 0;
    virtual void subscribeObject(const Fields& command) = 0;
    virtual void subscribeInteraction(const Fields& command) = 0;
    virtual bool pump() = 0;   // serves the RTI briefly; false when the connection is lost
    virtual void resign() = 0;

protected:
    // Not virtual: a listener is never deleted through this type, and the 1.3 ambassador's
    // destructor may throw, which an override would not be allowed to do.
    ~Federate() {}
};

// Runs a listener until QUIT, a lost connection, or a failure to join.
inline int run(Federate& federate, Output& output)
{
    Input input;
    input.start();

    bool joined = false;
    for (;;) {
        Fields command;
        while (input.next(command)) {
            const std::string& verb = command[0];
            if (verb == "QUIT") {
                if (joined) federate.resign();
                return 0;
            }
            try {
                if (verb == "JOIN") {
                    federate.join(command);
                    joined = true;
                    output.write("JOINED");
                }
                else if (verb == "OBJECT") federate.subscribeObject(command);
                else if (verb == "INTERACTION") federate.subscribeInteraction(command);
                else if (verb == "START") output.write("LISTENING");
                else throw std::runtime_error("Unknown command " + verb + ".");
            }
            catch (const std::runtime_error& error) {
                output.write(joined ? "PROBLEM" : "FATAL", error.what());
                output.flush();
                if (!joined) return 1;
            }
            output.flush();
        }

        if (!joined) {
            std::this_thread::sleep_for(std::chrono::milliseconds(20));
        } else if (!federate.pump()) {
            output.flush();
            return 1;
        }
        output.flush();
    }
}

} // namespace listener

#endif // LISTENER_IO_H
