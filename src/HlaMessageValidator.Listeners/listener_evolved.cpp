// Listens to an HLA Evolved (IEEE 1516-2010) federation and reports every message it receives.
// It never publishes, registers or sends anything of its own, and creates a federation only when told
// that there is no rtiexec: each federate then does so for itself, and nobody else sees it.
//
// Callbacks only record what arrived. It is reported after the RTI returns, because naming the
// sender and asking for current values are RTI calls, which are not allowed inside a callback.

#include "listener_io.h"

#include <map>
#include <memory>
#include <set>
#include <utility>

#include <RTI/RTIambassadorFactory.h>
#include <RTI/RTIambassador.h>
#include <RTI/LogicalTime.h>
#include <RTI/NullFederateAmbassador.h>

using listener::Fields;
using listener::toUtf8;
using listener::toWide;
namespace hla = rti1516e;

namespace {

struct Message {
    bool isInteraction;
    hla::ObjectInstanceHandle object;
    hla::InteractionClassHandle interaction;
    bool hasSender;
    hla::FederateHandle sender;
    std::string time;
    std::vector<std::pair<hla::AttributeHandle, std::string> > attributes;
    std::vector<std::pair<hla::ParameterHandle, std::string> > parameters;
    Message() : isInteraction(false), hasSender(false) {}
};

struct ObjectInstance {
    hla::ObjectClassHandle objectClass;
    std::string name;
    bool hasProducer;
    hla::FederateHandle producer;
    ObjectInstance() : hasProducer(false) {}
};

std::string hexOf(const hla::VariableLengthData& value) { return listener::toHex(value.data(), value.size()); }

class Ambassador : public hla::NullFederateAmbassador {
public:
    std::vector<Message> messages;
    std::map<hla::ObjectInstanceHandle, ObjectInstance> objects;
    std::vector<hla::ObjectInstanceHandle> discovered;
    std::vector<hla::ObjectInstanceHandle> removed;
    bool connected;
    std::string fault;

    Ambassador() : connected(true) {}

    void connectionLost(std::wstring const& description) throw (hla::FederateInternalError)
    {
        connected = false;
        fault = toUtf8(description);
    }

    void discoverObjectInstance(hla::ObjectInstanceHandle object, hla::ObjectClassHandle objectClass,
                                std::wstring const& name) throw (hla::FederateInternalError)
    {
        discover(object, objectClass, name);
    }

    void discoverObjectInstance(hla::ObjectInstanceHandle object, hla::ObjectClassHandle objectClass,
                                std::wstring const& name, hla::FederateHandle producer) throw (hla::FederateInternalError)
    {
        ObjectInstance& instance = discover(object, objectClass, name);
        instance.hasProducer = true;
        instance.producer = producer;
    }

    void reflectAttributeValues(hla::ObjectInstanceHandle object, hla::AttributeHandleValueMap const& values,
                                hla::VariableLengthData const&, hla::OrderType, hla::TransportationType,
                                hla::SupplementalReflectInfo info) throw (hla::FederateInternalError)
    {
        reflect(object, values, std::string(), info);
    }

    void reflectAttributeValues(hla::ObjectInstanceHandle object, hla::AttributeHandleValueMap const& values,
                                hla::VariableLengthData const&, hla::OrderType, hla::TransportationType,
                                hla::LogicalTime const& time, hla::OrderType,
                                hla::SupplementalReflectInfo info) throw (hla::FederateInternalError)
    {
        reflect(object, values, toUtf8(time.toString()), info);
    }

    void reflectAttributeValues(hla::ObjectInstanceHandle object, hla::AttributeHandleValueMap const& values,
                                hla::VariableLengthData const&, hla::OrderType, hla::TransportationType,
                                hla::LogicalTime const& time, hla::OrderType, hla::MessageRetractionHandle,
                                hla::SupplementalReflectInfo info) throw (hla::FederateInternalError)
    {
        reflect(object, values, toUtf8(time.toString()), info);
    }

    void receiveInteraction(hla::InteractionClassHandle interaction, hla::ParameterHandleValueMap const& values,
                            hla::VariableLengthData const&, hla::OrderType, hla::TransportationType,
                            hla::SupplementalReceiveInfo info) throw (hla::FederateInternalError)
    {
        receive(interaction, values, std::string(), info);
    }

    void receiveInteraction(hla::InteractionClassHandle interaction, hla::ParameterHandleValueMap const& values,
                            hla::VariableLengthData const&, hla::OrderType, hla::TransportationType,
                            hla::LogicalTime const& time, hla::OrderType,
                            hla::SupplementalReceiveInfo info) throw (hla::FederateInternalError)
    {
        receive(interaction, values, toUtf8(time.toString()), info);
    }

    void receiveInteraction(hla::InteractionClassHandle interaction, hla::ParameterHandleValueMap const& values,
                            hla::VariableLengthData const&, hla::OrderType, hla::TransportationType,
                            hla::LogicalTime const& time, hla::OrderType, hla::MessageRetractionHandle,
                            hla::SupplementalReceiveInfo info) throw (hla::FederateInternalError)
    {
        receive(interaction, values, toUtf8(time.toString()), info);
    }

    void removeObjectInstance(hla::ObjectInstanceHandle object, hla::VariableLengthData const&, hla::OrderType,
                              hla::SupplementalRemoveInfo) throw (hla::FederateInternalError)
    {
        removed.push_back(object);
    }

    void removeObjectInstance(hla::ObjectInstanceHandle object, hla::VariableLengthData const&, hla::OrderType,
                              hla::LogicalTime const&, hla::OrderType,
                              hla::SupplementalRemoveInfo) throw (hla::FederateInternalError)
    {
        removed.push_back(object);
    }

    void removeObjectInstance(hla::ObjectInstanceHandle object, hla::VariableLengthData const&, hla::OrderType,
                              hla::LogicalTime const&, hla::OrderType, hla::MessageRetractionHandle,
                              hla::SupplementalRemoveInfo) throw (hla::FederateInternalError)
    {
        removed.push_back(object);
    }

private:
    ObjectInstance& discover(hla::ObjectInstanceHandle object, hla::ObjectClassHandle objectClass, std::wstring const& name)
    {
        ObjectInstance& instance = objects[object];
        instance.objectClass = objectClass;
        instance.name = toUtf8(name);
        discovered.push_back(object);
        return instance;
    }

    void reflect(hla::ObjectInstanceHandle object, hla::AttributeHandleValueMap const& values,
                 const std::string& time, hla::SupplementalReflectInfo const& info)
    {
        messages.push_back(Message());
        Message& message = messages.back();
        message.object = object;
        message.time = time;
        message.hasSender = info.hasProducingFederate;
        message.sender = info.producingFederate;
        for (hla::AttributeHandleValueMap::const_iterator it = values.begin(); it != values.end(); ++it)
            message.attributes.push_back(std::make_pair(it->first, hexOf(it->second)));
    }

    void receive(hla::InteractionClassHandle interaction, hla::ParameterHandleValueMap const& values,
                 const std::string& time, hla::SupplementalReceiveInfo const& info)
    {
        messages.push_back(Message());
        Message& message = messages.back();
        message.isInteraction = true;
        message.interaction = interaction;
        message.time = time;
        message.hasSender = info.hasProducingFederate;
        message.sender = info.producingFederate;
        for (hla::ParameterHandleValueMap::const_iterator it = values.begin(); it != values.end(); ++it)
            message.parameters.push_back(std::make_pair(it->first, hexOf(it->second)));
    }
};

class EvolvedFederate : public listener::Federate {
public:
    explicit EvolvedFederate(listener::Output& output) : m_output(output), m_requestValues(false) {}

    // JOIN federation federate requestValues create [module ...]
    void join(const Fields& command)
    {
        if (command.size() < 5) throw std::runtime_error("JOIN needs a federation, a federate name and two options.");
        m_requestValues = command[3] == "1";
        const bool create = command[4] == "1";
        std::vector<std::wstring> modules;
        for (size_t i = 5; i < command.size(); ++i) modules.push_back(toWide(command[i]));

        try {
            // Created here, not earlier: MAK connects to the RTI as it is constructed.
            m_rti = hla::RTIambassadorFactory().createRTIambassador();
            m_rti->connect(m_ambassador, hla::HLA_EVOKED);
            if (create) {
                try { m_rti->createFederationExecution(toWide(command[1]), modules); }
                catch (hla::FederationExecutionAlreadyExists&) {}   // there is an rtiexec after all
                modules.clear();
            }
            m_rti->joinFederationExecution(toWide(command[2]), L"HLA Message Validator", toWide(command[1]), modules);
        }
        catch (hla::FederationExecutionDoesNotExist&) {
            throw std::runtime_error("There is no running federation named " + command[1] + ". Start it, or check the federation name and RID file.");
        }
        catch (hla::FederateNameAlreadyInUse&) {
            throw std::runtime_error("Another federate has already joined as " + command[2] + ". Choose Edit connection and enter another federate name.");
        }
        catch (hla::Exception& error) {
            throw std::runtime_error("The RTI refused the connection: " + toUtf8(error.what()));
        }
    }

    // OBJECT class attribute ...
    void subscribeObject(const Fields& command)
    {
        const std::string& name = command.at(1);
        try {
            hla::ObjectClassHandle objectClass;
            try { objectClass = m_rti->getObjectClassHandle(toWide(name)); }
            catch (hla::NameNotFound&) { m_output.writeAbsent("OBJECT", name, ""); return; }

            hla::AttributeHandleSet handles;
            for (size_t i = 2; i < command.size(); ++i) {
                try {
                    hla::AttributeHandle attribute = m_rti->getAttributeHandle(objectClass, toWide(command[i]));
                    m_attributes[std::make_pair(objectClass, attribute)] = command[i];
                    handles.insert(attribute);
                }
                catch (hla::NameNotFound&) { m_output.writeAbsent("OBJECT", name, command[i]); }
            }
            m_objectClasses[objectClass] = name;
            if (!handles.empty()) {
                m_rti->subscribeObjectClassAttributes(objectClass, handles);
                m_subscribed[objectClass] = handles;
            }
        }
        catch (hla::Exception& error) {
            throw std::runtime_error("Can't listen for " + name + ": " + toUtf8(error.what()));
        }
    }

    // INTERACTION class parameter ...
    void subscribeInteraction(const Fields& command)
    {
        const std::string& name = command.at(1);
        try {
            hla::InteractionClassHandle interaction;
            try { interaction = m_rti->getInteractionClassHandle(toWide(name)); }
            catch (hla::NameNotFound&) { m_output.writeAbsent("INTERACTION", name, ""); return; }

            for (size_t i = 2; i < command.size(); ++i) {
                try {
                    hla::ParameterHandle parameter = m_rti->getParameterHandle(interaction, toWide(command[i]));
                    m_parameters[std::make_pair(interaction, parameter)] = command[i];
                }
                catch (hla::NameNotFound&) { m_output.writeAbsent("INTERACTION", name, command[i]); }
            }
            m_interactions[interaction] = name;
            m_rti->subscribeInteractionClass(interaction);
        }
        catch (hla::Exception& error) {
            throw std::runtime_error("Can't listen for " + name + ": " + toUtf8(error.what()));
        }
    }

    bool pump()
    {
        try { m_rti->evokeMultipleCallbacks(0.05, 0.1); }
        catch (hla::Exception& error) {
            m_output.write("FATAL", "The RTI stopped delivering messages: " + toUtf8(error.what()));
            return false;
        }

        for (size_t i = 0; i < m_ambassador.messages.size(); ++i) report(m_ambassador.messages[i]);
        m_ambassador.messages.clear();
        requestCurrentValues();
        for (size_t i = 0; i < m_ambassador.removed.size(); ++i) m_ambassador.objects.erase(m_ambassador.removed[i]);
        m_ambassador.removed.clear();

        if (!m_ambassador.connected) m_output.write("FATAL", "The RTI connection was lost: " + m_ambassador.fault);
        return m_ambassador.connected;
    }

    void resign()
    {
        try {
            m_rti->resignFederationExecution(hla::NO_ACTION);
            m_rti->disconnect();
        }
        catch (hla::Exception& error) {
            m_output.write("PROBLEM", "The federation wasn't left cleanly: " + toUtf8(error.what()));
        }
    }

private:
    // A handle nobody asked for is reported as #handle, so that the app shows it instead of losing it.
    template <class Map, class Key, class Handle>
    static std::string nameOf(const Map& names, const Key& key, const Handle& handle)
    {
        typename Map::const_iterator it = names.find(key);
        return it != names.end() ? it->second : "#" + toUtf8(handle.toString());
    }

    std::string federateName(const hla::FederateHandle& federate)
    {
        std::map<hla::FederateHandle, std::string>::const_iterator known = m_federates.find(federate);
        if (known != m_federates.end()) return known->second;

        std::string name;
        try { name = toUtf8(m_rti->getFederateName(federate)); }
        catch (hla::Exception&) { name = "#" + toUtf8(federate.toString()); }   // it may have resigned already
        return m_federates[federate] = name;
    }

    void report(const Message& message)
    {
        Fields fields;
        if (message.isInteraction) {
            fields.push_back("INTERACTION");
            fields.push_back(nameOf(m_interactions, message.interaction, message.interaction));
            fields.push_back(message.hasSender ? federateName(message.sender) : "");
            fields.push_back(message.time);
            for (size_t i = 0; i < message.parameters.size(); ++i) {
                const hla::ParameterHandle& parameter = message.parameters[i].first;
                fields.push_back(nameOf(m_parameters, std::make_pair(message.interaction, parameter), parameter));
                fields.push_back(message.parameters[i].second);
            }
        }
        else {
            const ObjectInstance& object = m_ambassador.objects[message.object];
            fields.push_back("UPDATE");
            fields.push_back(nameOf(m_objectClasses, object.objectClass, object.objectClass));
            fields.push_back(object.name);
            fields.push_back(message.hasSender ? federateName(message.sender)
                             : object.hasProducer ? federateName(object.producer) : "");
            fields.push_back(message.time);
            for (size_t i = 0; i < message.attributes.size(); ++i) {
                const hla::AttributeHandle& attribute = message.attributes[i].first;
                fields.push_back(nameOf(m_attributes, std::make_pair(object.objectClass, attribute), attribute));
                fields.push_back(message.attributes[i].second);
            }
        }
        m_output.write(fields);
    }

    void requestCurrentValues()
    {
        for (size_t i = 0; m_requestValues && i < m_ambassador.discovered.size(); ++i) {
            const hla::ObjectInstanceHandle& object = m_ambassador.discovered[i];
            const hla::ObjectClassHandle& objectClass = m_ambassador.objects[object].objectClass;
            try { m_rti->requestAttributeValueUpdate(object, m_subscribed[objectClass], hla::VariableLengthData()); }
            catch (hla::ObjectInstanceNotKnown&) {}   // deleted since it was discovered
            catch (hla::Exception& error) {
                m_output.write("PROBLEM", "Can't ask for current values: " + toUtf8(error.what()));
            }
        }
        m_ambassador.discovered.clear();
    }

    listener::Output& m_output;
    bool m_requestValues;
    Ambassador m_ambassador;
    std::auto_ptr<hla::RTIambassador> m_rti;
    std::map<hla::ObjectClassHandle, std::string> m_objectClasses;
    std::map<hla::ObjectClassHandle, hla::AttributeHandleSet> m_subscribed;
    std::map<std::pair<hla::ObjectClassHandle, hla::AttributeHandle>, std::string> m_attributes;
    std::map<hla::InteractionClassHandle, std::string> m_interactions;
    std::map<std::pair<hla::InteractionClassHandle, hla::ParameterHandle>, std::string> m_parameters;
    std::map<hla::FederateHandle, std::string> m_federates;
};

} // namespace

int main()
{
    listener::Output output;
    EvolvedFederate federate(output);
    return listener::run(federate, output);
}
