using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace PDS.Models;

public sealed class AssetItem
{
    public string Name { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public string FullPath { get; set; } = string.Empty;
    public long Size { get; set; }
    public DateTime Modified { get; set; }
    public string Hash { get; set; } = string.Empty;
    public string SizeText => Size < 1024 ? $"{Size} B" : Size < 1_048_576 ? $"{Size / 1024d:0.0} KB" : $"{Size / 1_048_576d:0.00} MB";
    public string Icon => Type.ToUpperInvariant() switch
    {
        "WMO" => "🏰",
        "M2" => Name.Contains("tree", StringComparison.OrdinalIgnoreCase) ? "🌳" : "♟",
        "SKIN" => "⬡",
        "ANIM" or "BONE" or "SKEL" or "PHYS" => "⚙",
        "BLP" or "PNG" or "JPG" or "JPEG" or "DDS" => "▧",
        "ADT" or "WDT" => "⌗",
        "DBC" or "DB2" => "▤",
        "SQL" => "◫",
        "LUA" or "CS" or "CPP" => "⌨",
        _ => "◇"
    };
}

public sealed class TaskViewModel : INotifyPropertyChanged
{
    private bool _isDone;
    public string Title { get; set; } = string.Empty;
    public bool IsDone { get => _isDone; set { _isDone = value; OnPropertyChanged(); } }
    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class CommandItem
{
    public string Command { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
}

public sealed class ActivityItem
{
    public string Time { get; set; } = DateTime.Now.ToString("HH:mm");
    public string Text { get; set; } = string.Empty;
    public string State { get; set; } = "OK";
}

public sealed class CheckItem
{
    public string Icon { get; set; } = "✓";
    public string Name { get; set; } = string.Empty;
    public string Value { get; set; } = "OK";
    public bool IsOk { get; set; } = true;
}

public sealed class PatchProfile
{
    public string Name { get; set; } = "Patch-Z";
    public string FileName { get; set; } = "patch-Z.MPQ";
    public string Version { get; set; } = "v1.2.3";
    public string Description { get; set; } = "PDS Development Patch";
    public string Source { get; set; } = string.Empty;
    public string Target { get; set; } = string.Empty;
}


public sealed class QuickLaunchItemViewModel
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Program";
    public string Path { get; set; } = string.Empty;
    public string Category { get; set; } = "Tools";
    public string CategoryLabel { get; set; } = "Tools";
    public string Arguments { get; set; } = string.Empty;
    public bool IsEnabled { get; set; } = true;
    public ImageSource? IconSource { get; set; }

    public string Initials
    {
        get
        {
            string[] words = Name.Split(
                [' ', '-', '_', '.'],
                StringSplitOptions.RemoveEmptyEntries);

            if (words.Length == 0) return "PX";
            if (words.Length == 1)
                return words[0][..Math.Min(2, words[0].Length)].ToUpperInvariant();

            return string.Concat(words.Take(2).Select(word => char.ToUpperInvariant(word[0])));
        }
    }
}

public sealed class FileShortcutItem
{
    public string Name { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public string Icon { get; set; } = "◇";
    public string Kind { get; set; } = string.Empty;
}
