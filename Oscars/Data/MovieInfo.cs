using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Oscars.Data
{
	/// <summary>Facts about a film from Wikidata, plus the first paragraph of its English Wikipedia article.</summary>
	public class MovieFacts
	{
		public int? RuntimeMinutes { get; set; }
		public string? Directors { get; set; }
		public DateTime? Released { get; set; }
		public string? Genres { get; set; }
		public string? WikipediaUrl { get; set; }
		public string? Summary { get; set; }

		public string? RuntimeText => RuntimeMinutes is int m ? (m >= 60 ? $"{m / 60} h {m % 60} min" : $"{m} min") : null;
	}

	/// <summary>
	/// Looks up a film by its IMDb ID on Wikidata, and its summary on Wikipedia. Nothing is stored in the
	/// database; answers are kept in memory for a day so opening the same movie again is instant.
	/// </summary>
	public class MovieInfoService
	{
		private readonly HttpClient http;
		private static readonly ConcurrentDictionary<string, (DateTime Fetched, MovieFacts? Facts)> cache = new();
		private static readonly TimeSpan CacheTime = TimeSpan.FromDays(1);

		public MovieInfoService(HttpClient http)
		{
			this.http = http;
		}

		/// <summary>Returns null when the film isn't on Wikidata. Throws if Wikidata can't be reached.</summary>
		public async Task<MovieFacts?> GetFacts(string imdbId, CancellationToken cancel = default)
		{
			imdbId = imdbId.Trim();
			// The ID goes into a query, so only accept what an IMDb ID looks like.
			if (!Regex.IsMatch(imdbId, @"^tt\d{1,10}$"))
				return null;
			if (cache.TryGetValue(imdbId, out var cached) && DateTime.UtcNow - cached.Fetched < CacheTime)
				return cached.Facts;

			MovieFacts? facts = await FetchFromWikidata(imdbId, cancel);
			if (facts?.WikipediaUrl != null)
			{
				try
				{
					facts.Summary = await FetchSummary(facts.WikipediaUrl, cancel);
				}
				catch (Exception ex) when (ex is not OperationCanceledException)
				{
					// The facts are still worth showing without the summary.
				}
			}
			cache[imdbId] = (DateTime.UtcNow, facts);
			return facts;
		}

		async Task<MovieFacts?> FetchFromWikidata(string imdbId, CancellationToken cancel)
		{
			// Runtime (P2047), publication dates (P577), directors (P57), genres (P136) and the English Wikipedia article.
			// A film can have several runtimes, some marked outdated, in minutes, seconds or hours: take the
			// preferred one ("best rank") together with its unit.
			string sparql = $$"""
				SELECT ?runtime ?runtimeUnit ?date ?article
				  (GROUP_CONCAT(DISTINCT ?dirLabel; separator="|") AS ?directors)
				  (GROUP_CONCAT(DISTINCT ?genreLabel; separator="|") AS ?genres)
				WHERE {
				  ?item wdt:P345 "{{imdbId}}" .
				  OPTIONAL { ?item p:P2047 ?rt . ?rt a wikibase:BestRank ; psv:P2047 [ wikibase:quantityAmount ?runtime ; wikibase:quantityUnit ?runtimeUnit ] }
				  OPTIONAL { ?item wdt:P577 ?date }
				  OPTIONAL { ?item wdt:P57 ?dir . ?dir rdfs:label ?dirLabel . FILTER(LANG(?dirLabel) = "en") }
				  OPTIONAL { ?item wdt:P136 ?genre . ?genre rdfs:label ?genreLabel . FILTER(LANG(?genreLabel) = "en") }
				  OPTIONAL { ?article schema:about ?item ; schema:isPartOf <https://en.wikipedia.org/> }
				} GROUP BY ?item ?runtime ?runtimeUnit ?date ?article
				""";
			using var request = new HttpRequestMessage(HttpMethod.Post, "https://query.wikidata.org/sparql")
			{
				Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["query"] = sparql })
			};
			request.Headers.Accept.ParseAdd("application/sparql-results+json");
			using HttpResponseMessage response = await http.SendAsync(request, cancel);
			response.EnsureSuccessStatusCode();
			using JsonDocument doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancel));

			var rows = doc.RootElement.GetProperty("results").GetProperty("bindings").EnumerateArray().ToList();
			if (rows.Count == 0)
				return null;

			string? Value(JsonElement row, string name) =>
				row.TryGetProperty(name, out JsonElement v) ? v.GetProperty("value").GetString() : null;

			var facts = new MovieFacts();
			// A film has several release dates (festival premiere, countries...): show the earliest.
			foreach (JsonElement row in rows)
			{
				if (facts.RuntimeMinutes == null)
					facts.RuntimeMinutes = ToMinutes(Value(row, "runtime"), Value(row, "runtimeUnit"));
				if (DateTime.TryParse(Value(row, "date"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out DateTime date)
					&& (facts.Released == null || date < facts.Released))
					facts.Released = date;
				facts.WikipediaUrl ??= Value(row, "article");
			}

			JsonElement first = rows[0];
			string? directors = Value(first, "directors");
			if (!string.IsNullOrEmpty(directors))
				facts.Directors = string.Join(", ", directors.Split('|'));
			string? genres = Value(first, "genres");
			if (!string.IsNullOrEmpty(genres))
			{
				// Wikidata says "horror film", "drama film"...: drop " film", show at most three.
				var list = genres.Split('|').Select(g => Regex.Replace(g, @"\s+film$", "")).Distinct().Take(3).ToList();
				facts.Genres = string.Join(", ", list.Select(g => g.Length > 0 ? char.ToUpper(g[0]) + g.Substring(1) : g));
			}
			return facts;
		}

		/// <summary>A Wikidata runtime in minutes, or null for a unit that isn't a time unit we know.</summary>
		static int? ToMinutes(string? amount, string? unit)
		{
			if (!decimal.TryParse(amount, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal value) || value <= 0)
				return null;
			decimal? minutes = unit?.Split('/').Last() switch
			{
				"Q7727" => value,           // minute
				"Q11574" => value / 60,     // second
				"Q25235" => value * 60,     // hour
				_ => null
			};
			return minutes is decimal m ? (int)Math.Round(m, MidpointRounding.AwayFromZero) : null;
		}

		async Task<string?> FetchSummary(string wikipediaUrl, CancellationToken cancel)
		{
			// https://en.wikipedia.org/wiki/Sinners_(2025_film) → the page summary API for "Sinners_(2025_film)"
			string title = wikipediaUrl.Substring(wikipediaUrl.LastIndexOf("/wiki/", StringComparison.Ordinal) + 6);
			string url = "https://en.wikipedia.org/api/rest_v1/page/summary/" + Uri.EscapeDataString(Uri.UnescapeDataString(title));
			using JsonDocument doc = JsonDocument.Parse(await http.GetStringAsync(url, cancel));
			return doc.RootElement.TryGetProperty("extract", out JsonElement extract) ? extract.GetString() : null;
		}
	}
}
