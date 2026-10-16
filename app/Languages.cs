namespace BATraduction;

public record TargetLanguage(string Code, string Name, string PromptName)
{
    public override string ToString() => Name;
}

public static class TargetLanguages
{
    public static readonly TargetLanguage[] All =
    {
        new("fr", "Français", "French"),
        new("en", "English", "English"),
        new("es", "Español", "Spanish"),
        new("de", "Deutsch", "German"),
        new("it", "Italiano", "Italian"),
        new("pt", "Português (Brasil)", "Brazilian Portuguese"),
        new("pl", "Polski", "Polish"),
        new("ru", "Русский", "Russian"),
        new("tr", "Türkçe", "Turkish"),
        new("id", "Bahasa Indonesia", "Indonesian"),
        new("vi", "Tiếng Việt", "Vietnamese"),
        new("ko", "한국어", "Korean"),
        new("zh", "简体中文", "Simplified Chinese"),
        new("zh-TW", "繁體中文", "Traditional Chinese"),
    };

    public static TargetLanguage Find(string code) => All.FirstOrDefault(l => l.Code == code) ?? All[0];
}
