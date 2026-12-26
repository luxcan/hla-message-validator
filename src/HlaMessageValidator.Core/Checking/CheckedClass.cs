using Lxn.Hla.Fom.Wire;

namespace HlaMessageValidator.Core.Checking;

/// <summary>An object or interaction class to listen for, with the wire type of each of its members.</summary>
public sealed class CheckedClass {
    private readonly Dictionary<string, WireType> _types;

    internal CheckedClass(MessageKind kind, string name, IEnumerable<KeyValuePair<string, WireType>> members) {
        Kind = kind;
        Name = name;

        // The first declaration wins, as it does in the FOM library's own member lookup.
        _types = new Dictionary<string, WireType>(StringComparer.Ordinal);
        var names = new List<string>();
        foreach ((string member, WireType type) in members) {
            if (_types.TryAdd(member, type)) {
                names.Add(member);
            }
        }

        MemberNames = names;
    }

    /// <summary>Whether it is an object class or an interaction class.</summary>
    public MessageKind Kind { get; }

    /// <summary>The full class name, spelt as the RTI knows it.</summary>
    public string Name { get; }

    /// <summary>Every attribute or parameter, inherited ones first.</summary>
    public IReadOnlyList<string> MemberNames { get; }

    /// <summary>The wire type of a member.</summary>
    public bool TryGetType(string member, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out WireType? type) =>
        _types.TryGetValue(member, out type);
}
