namespace BuildingManagement.Mobile.Services;

/// <summary>
/// Applies <see cref="MobileStrings"/> to the static texts of a page tree once it is
/// shown, so every page supports Arabic, English, French and German without
/// duplicating markup. Texts without a translation stay as written.
/// </summary>
public static class MobileTextLocalizer
{
    public static void Apply(IVisualTreeElement root)
    {
        if (MobileLocalization.CurrentLanguage == "ar") return;
        foreach (var child in root.GetVisualChildren())
        {
            switch (child)
            {
                case Label label when !string.IsNullOrWhiteSpace(label.Text):
                    label.Text = MobileStrings.T(label.Text);
                    break;
                case Button button when !string.IsNullOrWhiteSpace(button.Text):
                    button.Text = MobileStrings.T(button.Text);
                    break;
                case Entry entry when !string.IsNullOrWhiteSpace(entry.Placeholder):
                    entry.Placeholder = MobileStrings.T(entry.Placeholder);
                    break;
                case Editor editor when !string.IsNullOrWhiteSpace(editor.Placeholder):
                    editor.Placeholder = MobileStrings.T(editor.Placeholder);
                    break;
                case Picker picker when !string.IsNullOrWhiteSpace(picker.Title):
                    picker.Title = MobileStrings.T(picker.Title);
                    break;
            }
            Apply(child);
        }
    }
}
