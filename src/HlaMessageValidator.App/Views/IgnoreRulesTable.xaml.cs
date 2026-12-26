using System.Collections;
using System.Windows;
using System.Windows.Controls;

namespace HlaMessageValidator.App.Views;

/// <summary>A table of ignore rules, each with a way to stop ignoring. Shows nothing when there are none.</summary>
public partial class IgnoreRulesTable : UserControl {
    public static readonly DependencyProperty RulesProperty = DependencyProperty.Register(nameof(Rules), typeof(IEnumerable), typeof(IgnoreRulesTable));

    public IgnoreRulesTable() => InitializeComponent();

    /// <summary>The <see cref="ViewModels.IgnoredIssueRow"/>s to show.</summary>
    public IEnumerable? Rules {
        get => (IEnumerable?)GetValue(RulesProperty);
        set => SetValue(RulesProperty, value);
    }

    /// <summary>The heading over each rule's detail: when it was added, or how many messages it ignored.</summary>
    public string DetailHeader {
        get => (string?)DetailColumn.Header ?? "";
        set => DetailColumn.Header = value;
    }
}
