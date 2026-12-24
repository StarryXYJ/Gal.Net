using System.ComponentModel;
using System.Text.Json;
using Avalonia.Controls;
using GalNet.Contracts.Builtins;
using GalNet.Editor.Abstraction.Services;
using GalNet.Game.Controls.Forms;

namespace GalNet.Editor.Controls;

internal static class SteamAchievementFieldEditor
{
    public static FieldEditorLease Create(FieldEditorContext context, IProjectContentSession? content)
    {
        var input = new ComboBox { Name = "SteamAchievementInput", HorizontalAlignment = global::Avalonia.Layout.HorizontalAlignment.Stretch };
        var disposed = false; var updating = false; var busy = false;
        void Refresh()
        {
            if (disposed) return;
            updating = true;
            try
            {
                var rows = content?.CaptureWorking().Configuration.Read(SteamProjectOptions.Section).Achievements.ToList() ?? [];
                var value = context.EffectiveValue;
                var id = value is { ValueKind: JsonValueKind.String } json ? json.GetString() : null;
                if (id is not null && !rows.Contains(id, StringComparer.Ordinal)) rows.Add(id);
                if (input.ItemsSource is not List<string> existing || !existing.SequenceEqual(rows, StringComparer.Ordinal)) input.ItemsSource = rows;
                input.SelectedItem = rows.FirstOrDefault(row => string.Equals(row, id, StringComparison.Ordinal));
                input.IsEnabled = context.IsEnabled && !busy;
            }
            finally { updating = false; }
        }
        void Changed(object? sender, PropertyChangedEventArgs args) => Refresh();
        input.SelectionChanged += async (_, _) =>
        {
            if (updating || disposed || busy || !context.IsEnabled || input.SelectedItem is not string selected) return;
            busy = true;
            try { await context.CommitAsync(new(JsonSerializer.SerializeToElement(selected))); }
            finally { busy = false; Refresh(); }
        };
        input.DropDownOpened += (_, _) => Refresh();
        context.PropertyChanged += Changed;
        if (content is not null) content.Changed += Refresh;
        Refresh();
        return new(input, () =>
        {
            disposed = true; context.PropertyChanged -= Changed;
            if (content is not null) content.Changed -= Refresh;
        });
    }
}
