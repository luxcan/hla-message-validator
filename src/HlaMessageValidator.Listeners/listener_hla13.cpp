// Listens to an HLA 1.3 federation and reports every message it receives.
// It never publishes, registers or sends anything of its own, and creates a federation only when told
// that there is no rtiexec: each federate then does so for itself, and nobody else sees it.
//
// Callbacks only record what arrived. It is reported after tick() returns, because asking for
// current values is an RTI call, which is not allowed inside a callback.

#include "listener_io.h"

#include <map>
#include <memory>
#include <utility>

// After the standard headers, because it defines NULL and pulls in <fstream>.
#include <NullFederateAmbassador.hh>
#include <fedtime.hh>

using listener::Fields;

namespace {

struct Message {
    bool isInteraction;
    RTI::ULong handle;   // an object instance, or an interaction class
    std::string time;
    std::vector<std::pair<RTI::ULong, std::string> > values;
};

struct ObjectInstance {
    RTI::ObjectClassHandle objectClass;
    std::string name;
    ObjectInstance() : objectClass(0) {}
};

std::string textOf(const RTI::Exception& error)
{
    std::string name = error._name ? error._name : "RTI exception";
    return error._reason && *error._reason ? name + ": " + error._reason : name;
}

std::string textOf(const RTI::FedTime& time)
{
    // The 1.3 API forgot the const on getPrintableString; it does not change the time.
    std::vector<char> text(time.getPrintableLength() + 1, '\0');
    const_cast<RTI::FedTime&>(time).getPrintableString(&text[0]);
    return &text[0];
}

class Ambassador : public NullFederateAmbassador {
public:
    std::vector<Message> messages;
    std::map<RTI::ObjectHandle, ObjectInstance> objects;
    std::vector<RTI::ObjectHandle> discovered;
    std::vector<RTI::ObjectHandle> removed;

    void discoverObjectInstance(RTI::ObjectHandle object, RTI::ObjectClassHandle objectClass, const char* name)
        throw (RTI::CouldNotDiscover, RTI::ObjectClassNotKnown, RTI::FederateInternalError)
    {
        ObjectInstance& instance = objects[object];
        instance.objectClass = objectClass;
        instance.name = name ? name : "";
        discovered.push_back(object);
    }

    void reflectAttributeValues(RTI::ObjectHandle object, const RTI::AttributeHandleValuePairSet& values, const char*)
        throw (RTI::ObjectNotKnown, RTI::AttributeNotKnown, RTI::FederateOwnsAttributes, RTI::FederateInternalError)
    {
        add(false, object, values, std::string());
    }

    void reflectAttributeValues(RTI::ObjectHandle object, const RTI::AttributeHandleValuePairSet& values,
                                const RTI::FedTime& time, const char*, RTI::EventRetractionHandle)
        throw (RTI::ObjectNotKnown, RTI::AttributeNotKnown, RTI::FederateOwnsAttributes,
               RTI::InvalidFederationTime, RTI::FederateInternalError)
    {
        add(false, object, values, textOf(time));
    }

    void receiveInteraction(RTI::InteractionClassHandle interaction, const RTI::ParameterHandleValuePairSet& values, const char*)
        throw (RTI::InteractionClassNotKnown, RTI::InteractionParameterNotKnown, RTI::FederateInternalError)
    {
        add(true, interaction, values, std::string());
    }

    void receiveInteraction(RTI::InteractionClassHandle interaction, const RTI::ParameterHandleValuePairSet& values,
                            const RTI::FedTime& time, const char*, RTI::EventRetractionHandle)
        throw (RTI::InteractionClassNotKnown, RTI::InteractionParameterNotKnown,
               RTI::InvalidFederationTime, RTI::FederateInternalError)
    {
        add(true, interaction, values, textOf(time));
    }

    void removeObjectInstance(RTI::ObjectHandle object, const char*)
        throw (RTI::ObjectNotKnown, RTI::FederateInternalError)
    {
        removed.push_back(object);
    }

    void removeObjectInstance(RTI::ObjectHandle object, const RTI::FedTime&, const char*, RTI::EventRetractionHandle)
        throw (RTI::ObjectNotKnown, RTI::InvalidFederationTime, RTI::FederateInternalError)
    {
        removed.push_back(object);
    }

private:
    template <class PairSet>
    void add(bool isInteraction, RTI::ULong handle, const PairSet& values, const std::string& time)
    {
        messages.push_back(Message());
        Message& message = messages.back();
        message.isInteraction = isInteraction;
        message.handle = handle;
        message.time = time;
        for (RTI::ULong i = 0; i < values.size(); ++i) {
            RTI::ULong length = 0;
            const char* value = values.getValuePointer(i, length);
            message.values.push_back(std::make_pair((RTI::ULong)values.getHandle(i), listener::toHex(value, value ? length : 0)));
        }
    }
};

class Hla13Federate : public listener::Federate {
public:
    explicit Hla13Federate(listener::Output& output) : m_output(output), m_requestValues(false) {}

    // JOIN federation federate requestValues create [fedFile]
    void join(const Fields& command)
    {
        if (command.size() < 5) throw std::runtime_error("JOIN needs a federation, a federate name and two options.");
        m_requestValues = command[3] == "1";
        const bool create = command[4] == "1";
        if (create && command.size() < 6) throw std::runtime_error("Without an rtiexec, the RTI needs the federation's .fed file.");
        try {
            // Created here, not earlier: MAK connects to the RTI as it is constructed.
            m_rti.reset(new RTI::RTIambassador());
            if (create) {
                try { m_rti->createFederationExecution(command[1].c_str(), command[5].c_str()); }
                catch (RTI::FederationExecutionAlreadyExists&) {}   // there is an rtiexec after all
            }
            m_rti->joinFederationExecution(command[2].c_str(), command[1].c_str(), &m_ambassador);
        }
        catch (RTI::FederationExecutionDoesNotExist&) {
            throw std::runtime_error("There is no running federation named " + command[1] + ". Start it, or check the federation name and RID file.");
        }
        catch (RTI::CouldNotOpenFED& error) {
            throw std::runtime_error("The RTI can't open the federation's .fed file. Put a copy of it, with the same file name, "
                                     "in the same folder as your first FOM file. " + textOf(error));
        }
        catch (RTI::ErrorReadingFED& error) {
            throw std::runtime_error("The RTI can't read the federation's .fed file. " + textOf(error));
        }
        catch (RTI::Exception& error) {
            throw std::runtime_error("The RTI refused the connection: " + textOf(error));
        }
    }

    // OBJECT class attribute ...
    void subscribeObject(const Fields& command)
    {
        const std::string& name = command.at(1);
        try {
            RTI::ObjectClassHandle objectClass;
            try { objectClass = m_rti->getObjectClassHandle(name.c_str()); }
            catch (RTI::NameNotFound&) { m_output.writeAbsent("OBJECT", name, ""); return; }

            std::shared_ptr<RTI::AttributeHandleSet> handles(
                RTI::AttributeHandleSetFactory::create((RTI::ULong)command.size()));
            for (size_t i = 2; i < command.size(); ++i) {
                try {
                    RTI::AttributeHandle attribute = m_rti->getAttributeHandle(command[i].c_str(), objectClass);
                    m_attributes[std::make_pair(objectClass, attribute)] = command[i];
                    handles->add(attribute);
                }
                catch (RTI::NameNotFound&) { m_output.writeAbsent("OBJECT", name, command[i]); }
            }
            m_objectClasses[objectClass] = name;
            if (handles->size() > 0) {
                m_rti->subscribeObjectClassAttributes(objectClass, *handles);
                m_subscribed[objectClass] = handles;
            }
        }
        catch (RTI::Exception& error) {
            throw std::runtime_error("Can't listen for " + name + ": " + textOf(error));
        }
    }

    // INTERACTION class parameter ...
    void subscribeInteraction(const Fields& command)
    {
        const std::string& name = command.at(1);
        try {
            RTI::InteractionClassHandle interaction;
            try { interaction = m_rti->getInteractionClassHandle(name.c_str()); }
            catch (RTI::NameNotFound&) { m_output.writeAbsent("INTERACTION", name, ""); return; }

            for (size_t i = 2; i < command.size(); ++i) {
                try {
                    RTI::ParameterHandle parameter = m_rti->getParameterHandle(command[i].c_str(), interaction);
                    m_parameters[std::make_pair(interaction, parameter)] = command[i];
                }
                catch (RTI::NameNotFound&) { m_output.writeAbsent("INTERACTION", name, command[i]); }
            }
            m_interactions[interaction] = name;
            m_rti->subscribeInteractionClass(interaction);
        }
        catch (RTI::Exception& error) {
            throw std::runtime_error("Can't listen for " + name + ": " + textOf(error));
        }
    }

    bool pump()
    {
        try { m_rti->tick(0.05, 0.1); }
        catch (RTI::Exception& error) {
            m_output.write("FATAL", "The RTI stopped delivering messages: " + textOf(error));
            return false;
        }

        for (size_t i = 0; i < m_ambassador.messages.size(); ++i) report(m_ambassador.messages[i]);
        m_ambassador.messages.clear();
        requestCurrentValues();
        for (size_t i = 0; i < m_ambassador.removed.size(); ++i) m_ambassador.objects.erase(m_ambassador.removed[i]);
        m_ambassador.removed.clear();
        return true;
    }

    void resign()
    {
        try { m_rti->resignFederationExecution(RTI::NO_ACTION); }
        catch (RTI::Exception& error) {
            m_output.write("PROBLEM", "The federation wasn't left cleanly: " + textOf(error));
        }
    }

private:
    // HLA 1.3 attribute and parameter handles are only unique within a class, so both are the key.
    typedef std::map<std::pair<RTI::ULong, RTI::ULong>, std::string> MemberNames;

    // A handle nobody asked for is reported as #handle, so that the app shows it instead of losing it.
    template <class Map, class Key>
    static std::string nameOf(const Map& names, const Key& key, RTI::ULong handle)
    {
        typename Map::const_iterator it = names.find(key);
        return it != names.end() ? it->second : "#" + std::to_string(handle);
    }

    void report(const Message& message)
    {
        Fields fields;
        RTI::ULong classHandle = message.handle;
        if (message.isInteraction) {
            fields.push_back("INTERACTION");
            fields.push_back(nameOf(m_interactions, classHandle, classHandle));
        }
        else {
            const ObjectInstance& object = m_ambassador.objects[message.handle];
            classHandle = object.objectClass;
            fields.push_back("UPDATE");
            fields.push_back(nameOf(m_objectClasses, classHandle, classHandle));
            fields.push_back(object.name);
        }
        fields.push_back("");   // HLA 1.3 does not say who sent a message
        fields.push_back(message.time);

        const MemberNames& names = message.isInteraction ? m_parameters : m_attributes;
        for (size_t i = 0; i < message.values.size(); ++i) {
            const RTI::ULong member = message.values[i].first;
            fields.push_back(nameOf(names, std::make_pair(classHandle, member), member));
            fields.push_back(message.values[i].second);
        }
        m_output.write(fields);
    }

    void requestCurrentValues()
    {
        for (size_t i = 0; m_requestValues && i < m_ambassador.discovered.size(); ++i) {
            const RTI::ObjectHandle object = m_ambassador.discovered[i];
            try { m_rti->requestObjectAttributeValueUpdate(object, *m_subscribed[m_ambassador.objects[object].objectClass]); }
            catch (RTI::ObjectNotKnown&) {}   // deleted since it was discovered
            catch (RTI::Exception& error) {
                m_output.write("PROBLEM", "Can't ask for current values: " + textOf(error));
            }
        }
        m_ambassador.discovered.clear();
    }

    listener::Output& m_output;
    bool m_requestValues;
    Ambassador m_ambassador;
    std::unique_ptr<RTI::RTIambassador> m_rti;
    std::map<RTI::ULong, std::string> m_objectClasses;
    std::map<RTI::ULong, std::shared_ptr<RTI::AttributeHandleSet> > m_subscribed;
    std::map<RTI::ULong, std::string> m_interactions;
    MemberNames m_attributes;
    MemberNames m_parameters;
};

} // namespace

int main()
{
    listener::Output output;
    Hla13Federate federate(output);
    return listener::run(federate, output);
}
