using System.Buffers.Binary;
using System.Text;
using HlaMessageValidator.Core.Checking;

namespace HlaMessageValidator.Core.Tests;

/// <summary>The made-up harbour FOMs, and messages and values that fit them.</summary>
internal static class Harbour {
    public const string Vessel = "HLAobjectRoot.Vessel";
    public const string Consignment = "HLAobjectRoot.Consignment";
    public const string BerthRequest = "HLAinteractionRoot.PortMessage.BerthRequest";

    public static LoadedFom Evolved { get; } = LoadedFom.Load([PathOf("Harbour-1516-2010.xml")]);

    public static LoadedFom Hla13 { get; } = LoadedFom.Load([PathOf("Harbour-1.3.fed"), PathOf("Harbour-1.3.omt")]);

    public static string PathOf(string file) => Path.Combine(AppContext.BaseDirectory, "TestData", file);

    public static FederationMessage Update(string className, params (string Name, byte[] Value)[] members) =>
        Message(MessageKind.ObjectUpdate, className, members);

    public static FederationMessage Interaction(string className, params (string Name, byte[] Value)[] members) =>
        Message(MessageKind.Interaction, className, members);

    public static byte[] Int16(short value) {
        byte[] bytes = new byte[2];
        BinaryPrimitives.WriteInt16BigEndian(bytes, value);
        return bytes;
    }

    public static byte[] Int32(int value) {
        byte[] bytes = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(bytes, value);
        return bytes;
    }

    public static byte[] Float64(double value) {
        byte[] bytes = new byte[8];
        BinaryPrimitives.WriteDoubleBigEndian(bytes, value);
        return bytes;
    }

    public static byte[] AsciiString(string text) => [.. Int32(text.Length), .. Encoding.ASCII.GetBytes(text)];

    private static FederationMessage Message(MessageKind kind, string className, (string Name, byte[] Value)[] members) =>
        new(1, new DateTimeOffset(2026, 1, 15, 9, 30, 0, TimeSpan.Zero), kind, className,
            kind == MessageKind.ObjectUpdate ? "Object1" : "", "Sender1", "",
            [.. members.Select(member => new MessageMember(member.Name, member.Value))]);
}
