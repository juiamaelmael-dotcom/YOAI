namespace OfflineAIAssistant.Views.Components;

/// <summary>A titled card. Put any single view inside it as content.</summary>
[ContentProperty(nameof(Body))]
public partial class SectionCard : ContentView
{
    public static readonly BindableProperty HeadingProperty = BindableProperty.Create(
        nameof(Heading),
        typeof(string),
        typeof(SectionCard),
        string.Empty,
        propertyChanged: OnHeadingChanged);

    public static readonly BindableProperty BodyProperty = BindableProperty.Create(
        nameof(Body),
        typeof(View),
        typeof(SectionCard),
        null,
        propertyChanged: OnBodyChanged);

    public SectionCard()
    {
        InitializeComponent();
    }

    public string Heading
    {
        get => (string)GetValue(HeadingProperty);
        set => SetValue(HeadingProperty, value);
    }

    public View? Body
    {
        get => (View?)GetValue(BodyProperty);
        set => SetValue(BodyProperty, value);
    }

    private static void OnHeadingChanged(BindableObject bindable, object oldValue, object newValue)
    {
        var card = (SectionCard)bindable;
        var text = newValue as string;
        card.HeadingLabel.Text = text;
        card.HeadingLabel.IsVisible = !string.IsNullOrWhiteSpace(text);
    }

    private static void OnBodyChanged(BindableObject bindable, object oldValue, object newValue)
    {
        ((SectionCard)bindable).BodyHost.Content = newValue as View;
    }
}