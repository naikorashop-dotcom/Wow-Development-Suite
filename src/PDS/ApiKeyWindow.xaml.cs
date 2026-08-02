using System.Windows;
using PDS.Services;

namespace PDS;

public partial class ApiKeyWindow : Window
{
    private readonly SecretService _secrets;
    private readonly string _provider;

    public ApiKeyWindow(SecretService secrets, string provider)
    {
        _secrets = secrets;
        _provider = provider;
        InitializeComponent();

        Title = $"{provider} API-Key";
        Heading.Text = $"{provider} API-Key";
        Hint.Text = provider == "Gemini"
            ? "Füge hier den Schlüssel aus Google AI Studio ein."
            : "Füge hier deinen OpenAI Platform API-Key ein.";
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(KeyBox.Password))
        {
            MessageBox.Show("Der API-Key darf nicht leer sein.");
            return;
        }

        _secrets.Save(_provider, KeyBox.Password.Trim());
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) =>
        DialogResult = false;
}
