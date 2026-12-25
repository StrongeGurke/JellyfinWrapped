using System.Globalization;

namespace Jellyfin.Plugin.JellyfinWrapped.Services;

/// <summary>The playful part: what kind of viewer somebody is, and what they achieved.</summary>
internal static class Character
{
    public static Badge? Persona(Stats s)
    {
        if (s.Seconds < 3600)
        {
            return null;
        }

        double Part(double value) => value / s.Seconds;
        var topSeries = s.TopSeries.FirstOrDefault();
        var old = s.Decades.Where(d => string.CompareOrdinal(d.Name, "2000s") < 0).Sum(d => d.Part);

        // Whoever is furthest above what would be ordinary gives the name.
        var candidates = new (double Score, Badge Badge)[]
        {
            (Part(s.MusicSeconds) / .6, new("soundtrack", "🎧", "The Soundtrack", "For you, a day without music is just background noise.")),
            (Part(s.Hours[..5].Sum()) / .22, new("owl", "🦉", "The Night Owl", "The best stories start when everyone else is asleep.")),
            (Part(s.Hours[5..10].Sum()) / .3, new("lark", "🌅", "The Early Bird", "Coffee, sunrise, and an episode before the world wakes up.")),
            (Part(s.Weekdays[5] + s.Weekdays[6]) / .55, new("weekender", "🛋️", "The Weekender", "You save it all up, then the sofa is yours.")),
            (topSeries is null ? 0 : Part(topSeries.Seconds) / .4, new("devotee", "💘", "The Devotee", $"Others zap around. You found {topSeries?.Title} and stayed.")),
            (Part(s.MovieSeconds) / .6, new("cinephile", "🎬", "The Cinephile", "One sitting, one story, credits included.")),
            ((s.Binge?.Count ?? 0) / 8d, new("binger", "🍿", "The Binge Artist", "\"Just one more\" is not a promise. It is a lifestyle.")),
            (old / .3, new("traveler", "🕰️", "The Time Traveler", "New releases can wait. The good old ones cannot.")),
            (s.Genres.Count >= 8 && s.Genres[0].Part < .22 ? 1.2 : 0, new("explorer", "🧭", "The Explorer", "No genre is safe from you, and that is a compliment.")),
        };
        var best = candidates.MaxBy(c => c.Score);
        return best.Score >= 1 ? best.Badge : new("regular", "✨", "The Connoisseur", "A bit of everything, always at the right moment.");
    }

    public static List<Badge> Badges(Stats s)
    {
        var hours = s.Seconds / 3600;
        var badges = new List<Badge>();
        void Add(bool earned, string id, string emoji, string title, FormattableString text)
        {
            if (earned)
            {
                badges.Add(new Badge(id, emoji, title, text.ToString(CultureInfo.InvariantCulture)));
            }
        }

        Add(hours >= 1000, "thousand", "🏆", "Four digits", $"{hours} hours watched");
        Add(hours is >= 500 and < 1000, "halfthousand", "🥇", "Half a thousand", $"{hours} hours watched");
        Add(hours is >= 100 and < 500, "hundred", "💯", "Three digits", $"{hours} hours watched");
        Add(s.LongestStreak?.Days >= 7, "streak", "🔥", "On fire", $"{s.LongestStreak?.Days} days in a row");
        Add(s.Binge?.Count >= 6, "binge", "🍿", "Just one more", $"{s.Binge?.Count} episodes in one day");
        Add(s.BusiestDay?.Seconds >= 8 * 3600, "marathon", "🏃", "Marathon", $"{s.BusiestDay?.Seconds / 3600} hours in one day");
        Add(s.Movies >= 50, "movies", "🎬", "Regular at the movies", $"{s.Movies} different movies");
        Add(s.Episodes >= 200, "episodes", "📺", "Episode collector", $"{s.Episodes} different episodes");
        Add(s.Genres.Count >= 12, "genres", "🧭", "Omnivore", $"{s.Genres.Count} genres");
        Add(s.Decades.Count >= 5, "decades", "🕰️", "Time machine", $"Titles from {s.Decades.Count} decades");
        Add(s.Rewatched.FirstOrDefault()?.Count >= 3, "rewatch", "🔁", "Comfort zone", $"{s.Rewatched.FirstOrDefault()?.Title}, {s.Rewatched.FirstOrDefault()?.Count} times");
        Add(s.Seconds > 0 && s.Hours[..5].Sum() >= 20 * 3600, "night", "🌙", "Night shift", $"{s.Hours[..5].Sum() / 3600} hours after midnight");
        Add(s.Songs >= 200, "songs", "🎧", "All ears", $"{s.Songs} different songs");
        Add(s.Clients.Count >= 4, "clients", "📱", "Everywhere", $"Watched with {s.Clients.Count} different apps");
        return badges;
    }
}
