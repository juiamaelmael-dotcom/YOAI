namespace OfflineAIAssistant.Views.Components;

/// <summary>One "caption on the left, value on the right" line.</summary>
public partial class InfoRow : ContentView
{
    public static readonly BindableProperty CaptionProperty = BindableProperty.Create(
        nameof(Caption),
        typeof(string),
        typeof(InfoRow),
        string.Empty,
        propertyChanged: (bindable, _, newValue) =>
            ((InfoRow)bindable).CaptionText.Text = newValue as string);

    public static readonly BindableProperty ValueProperty = BindableProperty.Create(
        nameof(Value),
        typeof(string),
        typeof(InfoRow),
        string.Empty,
        propertyChanged: (bindable, _, newValue) =>
            ((InfoRow)bindable).ValueText.Text = newValue as string);

    public InfoRow()
    {
        InitializeComponent();
    }

    public string Caption
    {
        get => (string)GetValue(CaptionProperty);
        set => SetValue(CaptionProperty, value);
    }

    public string Value
    {
        get => (string)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }
}