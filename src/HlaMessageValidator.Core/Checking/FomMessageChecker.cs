using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Wire;

namespace HlaMessageValidator.Core.Checking;

/// <summary>Checks federation messages against one FOM. Immutable, so any thread may use it.</summary>
public sealed class FomMessageChecker {
    private readonly Dictionary<(MessageKind Kind, string Name), CheckedClass> _classes = [];

    /// <summary>Resolves every class and member of <paramref name="fom"/> once, ready to check messages.</summary>
    /// <exception cref="ArgumentException">The document's HLA standard is unknown, so its classes have no RTI names.</exception>
    public FomMessageChecker(FomDocument fom) {
        ArgumentNullException.ThrowIfNull(fom);

        WireModel wire = WireModel.Create(fom);
        ModelFindings = wire.Findings;

        // The management object model is the RTI's own traffic, and the class roots carry no data. Subscribing
        // to a root would also hide the real class of any message whose class is not in this FOM.
        ObjectClasses = AddAll(fom.AllObjectClasses()
            .Where(objectClass => !objectClass.IsManagementObjectModel && !IsRoot(objectClass.QualifiedName))
            .Select(objectClass => new CheckedClass(
                MessageKind.ObjectUpdate,
                objectClass.GetRtiName(fom.Standard),
                objectClass.EffectiveAttributes()
                    .Where(member => !IsPrivilegeToDelete(member.Attribute.Name))
                    .Select(member => KeyValuePair.Create(member.Attribute.Name, TypeOf(wire, member.Attribute))))));

        InteractionClasses = AddAll(fom.AllInteractionClasses()
            .Where(interaction => !interaction.IsManagementObjectModel && !IsRoot(interaction.QualifiedName))
            .Select(interaction => new CheckedClass(
                MessageKind.Interaction,
                interaction.GetRtiName(fom.Standard),
                interaction.EffectiveParameters()
                    .Select(member => KeyValuePair.Create(member.Parameter.Name, TypeOf(wire, member.Parameter))))));
    }

    /// <summary>Datatype problems in the FOM itself. Values of these types cannot be fully checked.</summary>
    public IReadOnlyList<WireFinding> ModelFindings { get; }

    /// <summary>The object classes to subscribe to.</summary>
    public IReadOnlyList<CheckedClass> ObjectClasses { get; }

    /// <summary>The interaction classes to subscribe to.</summary>
    public IReadOnlyList<CheckedClass> InteractionClasses { get; }

    /// <summary>Checks every value in <paramref name="message"/>, and for an interaction that no parameter is missing.</summary>
    public CheckedMessage Check(FederationMessage message) {
        ArgumentNullException.ThrowIfNull(message);

        var findings = new List<MessageFinding>();
        if (!_classes.TryGetValue((message.Kind, message.ClassName), out CheckedClass? checkedClass)) {
            findings.Add(new MessageFinding(FindingCategory.Malformed, FindingCodes.ClassNotInFom, "", "", null, null,
                $"The class {message.ClassName} isn't in the FOM."));
            return new CheckedMessage(message, findings);
        }

        var wireFindings = new List<WireFinding>();
        foreach (MessageMember member in message.Members) {
            if (!checkedClass.TryGetType(member.Name, out WireType? type)) {
                findings.Add(new MessageFinding(FindingCategory.Malformed, FindingCodes.MemberNotInFom, member.Name, member.Name, null, null,
                    $"{member.Name} isn't defined for this class in the FOM."));
                continue;
            }

            wireFindings.Clear();
            WireDecoder.Validate(type, member.Value, 0, member.Value.Length, member.Name, wireFindings);
            findings.AddRange(wireFindings.Select(finding => FromWire(member.Name, finding)));
        }

        if (message.Kind == MessageKind.Interaction) {
            AddMissingParameters(checkedClass, message, findings);
        }

        return new CheckedMessage(message, findings);
    }

    /// <summary>Decodes one member of <paramref name="message"/> for display; null when the FOM does not define it.</summary>
    public WireDecodeResult? Decode(FederationMessage message, MessageMember member) {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(member);

        return _classes.TryGetValue((message.Kind, message.ClassName), out CheckedClass? checkedClass)
            && checkedClass.TryGetType(member.Name, out WireType? type)
                ? WireDecoder.Decode(type, member.Value, 0, member.Value.Length, member.Name)
                : null;
    }

    /// <summary>The name of a member's datatype as the FOM has it; empty when the FOM does not define the member.</summary>
    public string DatatypeOf(FederationMessage message, string member) {
        ArgumentNullException.ThrowIfNull(message);
        return _classes.TryGetValue((message.Kind, message.ClassName), out CheckedClass? checkedClass) && checkedClass.TryGetType(member, out WireType? type)
            ? type.Name
            : "";
    }

    private static void AddMissingParameters(CheckedClass checkedClass, FederationMessage message, List<MessageFinding> findings) {
        var present = message.Members.Select(member => member.Name).ToHashSet(StringComparer.Ordinal);
        foreach (string name in checkedClass.MemberNames) {
            if (!present.Contains(name)) {
                findings.Add(new MessageFinding(FindingCategory.MissingParameter, FindingCodes.MissingParameter, name, name, null, null,
                    $"The interaction arrived without {name}."));
            }
        }
    }

    private static MessageFinding FromWire(string member, WireFinding finding) =>
        new(CategoryOf(finding), finding.Code, member, finding.FieldPath, finding.Offset, finding.Length, finding.Message, finding.Expected, finding.Actual);

    private static FindingCategory CategoryOf(WireFinding finding) => finding.Kind switch {
        // Checked before the severity: a value with no type information is only Info there, but it was not checked.
        WireFindingKind.UnresolvedType or WireFindingKind.LimitExceeded => FindingCategory.NotChecked,
        _ when finding.Severity == DiagnosticSeverity.Info => FindingCategory.Note,
        WireFindingKind.NonZeroPadding => FindingCategory.Minor,
        WireFindingKind.EnumValueNotInFom => FindingCategory.ValueNotInFom,
        _ => FindingCategory.Malformed,
    };

    private static bool IsRoot(string qualifiedName) => HlaWellKnownNames.WithoutRoot(qualifiedName).Length == 0;

    private static bool IsPrivilegeToDelete(string attribute) =>
        attribute is HlaWellKnownNames.PrivilegeToDelete or HlaWellKnownNames.Hla13PrivilegeToDelete;

    private static WireType TypeOf(WireModel wire, FomAttribute attribute) =>
        wire.TryGetMemberType(attribute, out WireType? type) ? type : throw MissingType(attribute.Name);

    private static WireType TypeOf(WireModel wire, FomParameter parameter) =>
        wire.TryGetMemberType(parameter, out WireType? type) ? type : throw MissingType(parameter.Name);

    private static InvalidOperationException MissingType(string member) =>
        new($"The wire model has no type for {member}, although both came from the same FOM.");

    private List<CheckedClass> AddAll(IEnumerable<CheckedClass> classes) {
        var added = new List<CheckedClass>();
        foreach (CheckedClass checkedClass in classes) {
            if (_classes.TryAdd((checkedClass.Kind, checkedClass.Name), checkedClass)) {
                added.Add(checkedClass);
            }
        }

        return added;
    }
}
