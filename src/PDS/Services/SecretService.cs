using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace PDS.Services;

public sealed class SecretService
{
    private readonly string _directory;

    public SecretService()
    {
        _directory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PDS");
        Directory.CreateDirectory(_directory);
    }

    public void Save(string provider, string value)
    {
        byte[] plain = Encoding.UTF8.GetBytes(value);
        byte[] encrypted = ProtectedData.Protect(
            plain, null, DataProtectionScope.CurrentUser);
        File.WriteAllBytes(GetPath(provider), encrypted);
    }

    public string? Load(string provider)
    {
        string environmentName = provider switch
        {
            "Gemini" => "GEMINI_API_KEY",
            "OpenAI" => "OPENAI_API_KEY",
            _ => string.Empty
        };

        if (!string.IsNullOrEmpty(environmentName))
        {
            string? environmentValue =
                Environment.GetEnvironmentVariable(environmentName);
            if (!string.IsNullOrWhiteSpace(environmentValue))
                return environmentValue;
        }

        string path = GetPath(provider);
        if (!File.Exists(path)) return null;

        try
        {
            byte[] encrypted = File.ReadAllBytes(path);
            byte[] plain = ProtectedData.Unprotect(
                encrypted, null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(plain);
        }
        catch
        {
            return null;
        }
    }

    public void Delete(string provider)
    {
        string path = GetPath(provider);
        if (File.Exists(path)) File.Delete(path);
    }

    private string GetPath(string provider)
    {
        string safe = provider.ToLowerInvariant() switch
        {
            "gemini" => "gemini-key.bin",
            "openai" => "openai-key.bin",
            _ => "unused-key.bin"
        };
        return Path.Combine(_directory, safe);
    }
}
