using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using HlaMessageValidator.Core.Checking;

namespace HlaMessageValidator.App.Views;

/// <summary>Shows a value's bytes in groups of eight, with the wrong ones marked and the missing ones as a box that counts them.</summary>
public sealed class BytesView : TextBlock {
    public static readonly DependencyProperty BytesProperty = DependencyProperty.Register(
        nameof(Bytes), typeof(IReadOnlyList<byte>), typeof(BytesView), new PropertyMetadata(null, OnContentChanged));

    public static readonly DependencyProperty FindingsProperty = DependencyProperty.Register(
        nameof(Findings), typeof(IReadOnlyList<MessageFinding>), typeof(BytesView), new PropertyMetadata(null, OnContentChanged));

    private const int BytesPerGroup = 8;
    private const int MostShown = 256;
    private const int ShownBeforeFirstMark = 64;

    // The last wins where two are on the same byte.
    private enum Mark {
        None,
        Minor,
        NotInFom,
        Wrong,
    }

    public BytesView() {
        TextWrapping = TextWrapping.Wrap;
        FontFamily = new FontFamily("Cascadia Mono, Consolas");
        FontSize = 12;
        LineHeight = 20;
        SetResourceReference(ForegroundProperty, "TextSecondary");
    }

    // Not byte[]: the XAML compiler rejects a property of an array type inside a template.
    public IReadOnlyList<byte>? Bytes {
        get => (IReadOnlyList<byte>?)GetValue(BytesProperty);
        set => SetValue(BytesProperty, value);
    }

    public IReadOnlyList<MessageFinding>? Findings {
        get => (IReadOnlyList<MessageFinding>?)GetValue(FindingsProperty);
        set => SetValue(FindingsProperty, value);
    }

    private static void OnContentChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e) => ((BytesView)sender).Render();

    private void Render() {
        Inlines.Clear();
        if (Bytes is not { } bytes) {
            return;
        }

        List<MessageFinding> faults = [.. (Findings ?? []).Where(finding => MarkOf(finding) != Mark.None)];
        List<(int Start, int End, Mark Mark)> marks = [.. faults
            .Where(finding => finding is { Offset: not null, Length: > 0 })
            .Select(finding => (finding.Offset!.Value, (int)Math.Min((long)finding.Offset.Value + finding.Length!.Value, bytes.Count), MarkOf(finding)))
            .Where(mark => mark.Item1 < mark.Item2)];

        // A long value is shown around its first fault, starting on a whole group.
        int first = bytes.Count > MostShown && marks.Count > 0 ? Math.Max(marks.Min(mark => mark.Start) - ShownBeforeFirstMark, 0) / BytesPerGroup * BytesPerGroup : 0;
        int end = Math.Min(first + MostShown, bytes.Count);
        if (first > 0) {
            Inlines.Add(new Run($"{FindingText.Bytes(first)} not shown  "));
        }

        for (int i = first; i < end;) {
            // Neighbours that are marked alike go in one box, up to the end of their group.
            Mark mark = MarkAt(i);
            int start = i;
            do {
                i++;
            }
            while (i < end && i % BytesPerGroup != 0 && MarkAt(i) == mark);

            string text = string.Join(' ', bytes.Skip(start).Take(i - start).Select(value => value.ToString("x2", CultureInfo.InvariantCulture)));
            Inlines.Add(mark == Mark.None ? new Run(text) : Box(text, mark));
            Inlines.Add(new Run(i % BytesPerGroup == 0 ? "  " : " "));
        }

        if (end < bytes.Count) {
            Inlines.Add(new Run($"{FindingText.Bytes(bytes.Count - end)} not shown  "));
        }

        long missing = faults.Select(finding => FindingText.For(finding).MissingBytes).DefaultIfEmpty(0).Max();
        if (missing > 0) {
            Inlines.Add(Box($"{FindingText.Bytes(missing)} missing", Mark.Wrong, isMissing: true));
        }

        Mark MarkAt(int index) => marks.Where(mark => index >= mark.Start && index < mark.End).Select(mark => mark.Mark).DefaultIfEmpty(Mark.None).Max();
    }

    private static Mark MarkOf(MessageFinding finding) => finding.Category switch {
        FindingCategory.Malformed => Mark.Wrong,
        FindingCategory.ValueNotInFom => Mark.NotInFom,
        FindingCategory.Minor => Mark.Minor,
        _ => Mark.None,
    };

    private static InlineUIContainer Box(string text, Mark mark, bool isMissing = false) {
        (string ink, string line) = mark switch {
            Mark.Minor => ("ResultMinor", "ResultMinor"),
            Mark.NotInFom => ("ResultValueText", "ResultValue"),
            _ => (isMissing ? "ResultBad" : "ResultBadText", "ResultBad"),
        };
        var label = new TextBlock { Text = text, Margin = new Thickness(4, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center, LineHeight = double.NaN };
        label.SetResourceReference(ForegroundProperty, ink);

        var outline = new System.Windows.Shapes.Rectangle { RadiusX = 3, RadiusY = 3, StrokeThickness = 1 };
        outline.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, line);
        if (isMissing) {
            outline.StrokeDashArray = [3, 2];
        }

        var box = new Grid { Height = 18 };
        box.Children.Add(outline);
        box.Children.Add(label);
        return new InlineUIContainer(box) { BaselineAlignment = BaselineAlignment.Center };
    }
}
