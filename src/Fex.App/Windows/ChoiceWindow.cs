using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Fex.App.Appearance;

namespace Fex.App.Windows;

/// <summary>A question with several answers below each other. The result is the index of the answer, or -1.</summary>
internal sealed class ChoiceWindow : Window
{
    /// <param name="answers">The first one is the default.</param>
    public ChoiceWindow(string question, IReadOnlyList<string> explanation, IReadOnlyList<string> answers)
    {
        Title = "fex";
        Width = 500;
        MaxHeight = 640;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.Themed(BackgroundProperty, "Content").Themed(ForegroundProperty, "Text");
        AutomationProperties.SetName(this, question);
        AutomationProperties.SetHelpText(this, string.Join(" ", explanation));

        var heading = new TextBlock { Text = question, FontSize = 18, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        Answers = [.. answers.Select((answer, i) =>
        {
            var button = new Button
            {
                Content = new TextBlock { Text = answer, TextWrapping = TextWrapping.Wrap }, IsDefault = i == 0, Padding = new Thickness(14, 9), HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
            };
            AutomationProperties.SetName(button, answer);
            if (i == 0)
                button.Classes.Add("primary");
            button.Click += (_, _) => Close(i);
            return button;
        })];
        var texts = explanation.Select(t => new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, LineHeight = 19 });
        var buttons = new StackPanel { Spacing = 8, Margin = new Thickness(0, 6, 0, 0) };
        buttons.Children.AddRange(Answers);
        var content = new StackPanel { Margin = new Thickness(22), Spacing = 12 };
        content.Children.AddRange([heading, .. texts, buttons]);
        Content = new ScrollViewer { Content = content };
        Opened += (_, _) => Answers[0].Focus();
        KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape)
                return;
            e.Handled = true;
            Close(-1);
        };
    }

    internal IReadOnlyList<Button> Answers { get; }
}

/// <summary>Asks for a line of text. The result is null if the user cancels.</summary>
internal sealed class InputWindow : Window
{
    public InputWindow(string title, string label, string yes)
    {
        Title = title;
        Width = 420;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.Themed(BackgroundProperty, "Content").Themed(ForegroundProperty, "Text");

        Input = new TextBox();
        AutomationProperties.SetName(Input, label);
        Yes = new Button { Content = yes, IsDefault = true, IsEnabled = false, MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center };
        var no = new Button { Content = "Cancel", IsCancel = true, MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center };
        Input.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty)
                Yes.IsEnabled = !string.IsNullOrWhiteSpace(Input.Text);
        };
        Yes.Click += (_, _) => Close(Input.Text);
        no.Click += (_, _) => Close(null);
        Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap },
                Input,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Children = { Yes, no },
                },
            },
        };
        Opened += (_, _) => Input.Focus();
    }

    internal TextBox Input { get; }

    internal Button Yes { get; }
}
