using System.Globalization;
using HlaMessageValidator.Core.Checking;

namespace HlaMessageValidator.App.ViewModels;

/// <summary>The selected message in full.</summary>
public sealed class MessageDetails {
    private readonly MessageReview _review;

    public MessageDetails(FomMessageChecker checker, MessageRow row, bool canIgnore) {
        ArgumentNullException.ThrowIfNull(row);

        Row = row;
        _review = new MessageReview(checker, row.Message);
        Members = [.. _review.Members.Select(member => new MemberRow(member, canIgnore))];

        FederationMessage received = row.Message.Message;
        string sender = received.Sender.Length > 0 ? $" from {received.Sender}" : "";
        string time = received.LogicalTime.Length > 0 ? $", logical time {received.LogicalTime}" : "";
        Received = string.Create(CultureInfo.InvariantCulture, $"Message #{received.Sequence:N0}, received {row.Time}{sender}{time}");

        Problem = _review.Problem is { } problem ? new ProblemRow(new RepeatedFinding(problem, 1), canIgnore) : null;
        int malformed = _review.Members.Count(member => member.Result == ReviewResult.Malformed);
        int values = _review.Members.Count(member => member.Result == ReviewResult.ValueNotInFom);
        int missing = _review.Members.Count(member => member.Result == ReviewResult.Missing);
        int minor = _review.Members.Count(member => member.Result == ReviewResult.Minor);
        int ignored = _review.Members.Count(member => member.Result == ReviewResult.Ignored);
        string noun = row.IsInteraction ? "parameter" : "attribute";
        string ofCarried = $" of {received.Members.Count} {noun}{(received.Members.Count == 1 ? "" : "s")}";
        Verdict = string.Join(", ", new[] {
            _review.Problem is { IsError: true } whole ? FindingText.For(whole).Headline : "",
            malformed > 0 ? $"{malformed}{ofCarried} malformed" : "",
            values > 0 ? $"{values}{(malformed > 0 ? "" : ofCarried)} with {(values == 1 ? "a value" : "values")} not in FOM" : "",
            missing > 0 ? $"{missing}{(malformed + values > 0 ? "" : missing == 1 ? " parameter" : " parameters")} missing" : "",
            minor > 0 ? $"{minor} minor" : "",
            ignored > 0 ? $"{ignored} ignored" : "",
        }.Where(part => part.Length > 0));
    }

    public MessageRow Row { get; }

    public string KindTag => Row.IsInteraction ? "Interaction" : "Object";

    /// <summary>The class beside the name. An interaction's name already is its class.</summary>
    public string ClassName => Row.IsInteraction ? "" : Row.Kind;

    public string Received { get; }

    public string Verdict { get; }

    /// <summary>What is wrong with the message as a whole; null when only its values are judged.</summary>
    public ProblemRow? Problem { get; }

    public string MemberHeading => Row.IsInteraction ? "Parameter" : "Attribute";

    public IReadOnlyList<MemberRow> Members { get; }

    /// <summary>The message as text.</summary>
    public string ToText() => _review.ToText();
}
