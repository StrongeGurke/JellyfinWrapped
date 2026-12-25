using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyfinWrapped.Api;
using Jellyfin.Plugin.JellyfinWrapped.Configuration;
using Jellyfin.Plugin.JellyfinWrapped.Services;
using Xunit;

namespace Unit;

public class AiTests
{
    private const string Good = """
        Sure! Here it is:
        ```json
        {
          "persona": { "emoji": "🦉🦉", "title": "Captain Midnight", "text": "Sleep is for others." },
          "headlines": { "total": "So many hours", "unknown": "x", "genres": 5 },
          "slides": [ { "emoji": "abc", "title": "An award", "text": "For you." }, { "text": "no title" }, "nonsense", ],
          "order": [ "genres", "total", "genres", "nope" ],
          "theme": { "name": "Noir", "accent": "#FFCC00", "accent2": "red", "background": "#101010", "text": "#111111", "effect": "stars", "font": "comic" },
          "closing": "See you."
        }
        ```
        """;

    [Fact]
    public void A_wrapped_answer_is_read_and_cleaned()
    {
        var design = AiService.Parse(Good)!;
        Assert.Equal(new AiPersona("🦉", "Captain Midnight", "Sleep is for others."), design.Persona);
        Assert.Equal(["total"], design.Headlines.Keys);
        Assert.Equal(new AiSlide("✨", "An award", "For you."), Assert.Single(design.Slides));
        Assert.Equal(["genres", "total"], design.Order);
        // Unreadable text color, unknown font and invalid color are replaced.
        Assert.Equal(new AiTheme("Noir", "#ffcc00", "#ffcc00", "#101010", "#ffffff", "stars", null), design.Theme);
    }

    [Theory]
    [InlineData("")]
    [InlineData("I cannot do that.")]
    [InlineData("{ broken")]
    [InlineData("{}")]
    [InlineData("{ \"slides\": \"text\", \"theme\": [], \"persona\": 3 }")]
    [InlineData("{ \"slides\": [], \"slides\": [] }")]
    [InlineData("[{}]")]
    public void Unusable_answers_are_refused(string answer) => Assert.Null(AiService.Parse(answer));

    [Fact]
    public void Long_texts_and_many_slides_are_cut()
    {
        var slides = string.Join(",", Enumerable.Repeat("{\"title\":\"" + new string('a', 500) + "\",\"text\":\"" + string.Concat(Enumerable.Repeat("😀", 900)) + "\"}", 40));
        var design = AiService.Parse("{\"slides\":[" + slides + "]}")!;
        Assert.Equal(6, design.Slides.Count);
        Assert.All(design.Slides, s => Assert.True(s.Title.Length <= 90 && s.Text.Length <= 420 && !char.IsHighSurrogate(s.Text[^2])));
    }

    [Fact]
    public void Contrast_follows_the_standard()
    {
        Assert.Equal(21, AiService.Contrast("#ffffff", "#000000"), 1);
        Assert.Equal(1, AiService.Contrast("#808080", "#808080"), 3);
    }

    [Fact]
    public void The_prompt_names_titles_but_not_what_is_missing()
    {
        var stats = StatsBuilder.Build(
            [new Watched(new DateTime(2026, 5, 1, 20, 0, 0), 5400, "Movie", "m", "m", "Sintel", null, null, ["Fantasy"], 2010, "Web", false)],
            Period.Parse("2026")!,
            new DateOnly(2026, 12, 25));
        var prompt = AiService.Prompt(stats, "like a pirate", "German", "House style");
        Assert.Contains("Sintel (2010)", prompt);
        Assert.Contains("like a pirate", prompt);
        Assert.Contains("Language of all texts: German", prompt);
        Assert.Contains("\"favoriteWeekday\": \"Friday\"", prompt);
        Assert.Contains("House style", prompt);
    }

    [Fact]
    public void Answers_of_both_formats_are_understood()
    {
        Assert.Equal("ab", AiClient.Answer("anthropic", JsonNode.Parse("""{"stop_reason":"end_turn","content":[{"type":"thinking","thinking":""},{"type":"text","text":"a"},{"type":"text","text":"b"}]}""")));
        Assert.Equal("hi", AiClient.Answer("openai", JsonNode.Parse("""{"choices":[{"message":{"role":"assistant","content":"hi"}}]}""")));
        Assert.Null(AiClient.Answer("gemini", JsonNode.Parse("{\"choices\":[]}")));
        Assert.Throws<AiException>(() => AiClient.Answer("anthropic", JsonNode.Parse("""{"stop_reason":"refusal","content":[]}""")));
    }

    [Fact]
    public void Targets_are_checked()
    {
        Assert.Equal("claude-opus-5-6", AiClient.Target("anthropic", null, "k", " ").Model);
        Assert.Equal("http://localhost:11434/v1", AiClient.Target("custom", "http://localhost:11434/v1/", null, "llama").Url);
        // The address of a known provider cannot be replaced.
        Assert.Equal("https://api.openai.com/v1", AiClient.Target("openai", "http://evil", "k", "m").Url);
        Assert.Throws<AiException>(() => AiClient.Target("openai", null, "", "m"));
        Assert.Throws<AiException>(() => AiClient.Target("openai", null, "a\nb", "m"));
        Assert.Throws<AiException>(() => AiClient.Target("custom", "file:///etc/passwd", null, "m"));
        Assert.Throws<AiException>(() => AiClient.Target("", null, "k", "m"));
    }

    [Fact]
    public void Slides_of_the_server_are_read_line_by_line()
    {
        var slides = UserController.Custom("🎉 | Thanks | For {hours} hours | really\n\nbroken\n | Only a title");
        Assert.Equal([new AiSlide("🎉", "Thanks", "For {hours} hours | really"), new AiSlide("", "Only a title", "")], slides);
    }

    [Fact]
    public void Slide_lists_keep_known_ones_once()
    {
        Assert.Equal(["total", "intro"], Choices.SlideList(["total", " intro", "total", "x"]));
        Assert.Null(Choices.SlideList(["x", ""]));
        Assert.Null(Choices.SlideList(null));
    }

    [Fact]
    public void The_script_is_added_once()
    {
        var page = ScriptInjectionStartupFilter.Inject("<html><body>x</body></html>", "1");
        Assert.Contains("JellyfinWrapped/client.js?v=1", page);
        Assert.Equal(page, ScriptInjectionStartupFilter.Inject(page, "1"));
        _ = new PluginConfiguration();
    }
}
