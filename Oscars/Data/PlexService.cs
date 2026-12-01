using System.Text.Json;

namespace Oscars.Data
{
	/// <summary>
	/// What's in the movie libraries on our Plex server, and the link that opens each movie in Plex.
	/// Movies are found by IMDb ID; a movie without one is found by title, if exactly one Plex movie has it.
	/// </summary>
	public class PlexLibrary
	{
		public static readonly PlexLibrary Empty = new("", new(), new());

		private readonly string machineIdentifier;
		private readonly Dictionary<string, string> ratingKeyByImdb;
		private readonly Dictionary<string, string?> ratingKeyByTitle; // null: several Plex movies share the title

		public PlexLibrary(string machineIdentifier, Dictionary<string, string> ratingKeyByImdb, Dictionary<string, string?> ratingKeyByTitle)
		{
			this.machineIdentifier = machineIdentifier;
			this.ratingKeyByImdb = ratingKeyByImdb;
			this.ratingKeyByTitle = ratingKeyByTitle;
		}

		public int Count => ratingKeyByImdb.Count;

		/// <summary>The Plex link for a movie, or null when it isn't on the Plex server.</summary>
		public string? LinkFor(string? imdbId, string? title)
		{
			if (machineIdentifier.Length == 0)
				return null;
			string? ratingKey = null;
			if (!string.IsNullOrWhiteSpace(imdbId))
				ratingKeyByImdb.TryGetValue(imdbId.Trim(), out ratingKey);
			else if (!string.IsNullOrWhiteSpace(title))
				ratingKeyByTitle.TryGetValue(ImportPlanner.Normalize(title), out ratingKey);
			if (ratingKey == null)
				return null;
			// Opens the movie in Plex's web app; works for everyone the library is shared with.
			return $"https://app.plex.tv/desktop/#!/server/{machineIdentifier}/details?key={Uri.EscapeDataString("/library/metadata/" + ratingKey)}";
		}
	}

	/// <summary>
	/// Reads the movie libraries from our Plex Media Server. Needs two settings (user secrets locally,
	/// environment variables in Docker): Plex:Url (e.g. http://host.docker.internal:32400) and Plex:Token.
	/// Without them there are simply no Plex buttons. The library list is kept for a few minutes, so a
	/// movie added to Plex gets its button shortly after without anyone doing anything.
	/// </summary>
	public class PlexService
	{
		private static readonly TimeSpan RefreshAfter = TimeSpan.FromMinutes(5);
		private static readonly TimeSpan RetryAfterError = TimeSpan.FromMinutes(1);

		// The library list is shared by all pages (one per Plex address), and refreshed by one page at a time.
		private sealed class Cache
		{
			public readonly SemaphoreSlim Lock = new(1, 1);
			public PlexLibrary Library = PlexLibrary.Empty;
			public DateTime NextRefresh = DateTime.MinValue;
			public string? LastError;
		}
		private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Cache> caches = new();

		private readonly HttpClient http;
		private readonly string? baseUrl;
		private readonly string? token;

		public PlexService(HttpClient http, IConfiguration configuration)
		{
			this.http = http;
			baseUrl = configuration["Plex:Url"]?.TrimEnd('/');
			token = configuration["Plex:Token"];
		}

		public bool IsConfigured => !string.IsNullOrWhiteSpace(baseUrl) && !string.IsNullOrWhiteSpace(token);

		/// <summary>Why the last refresh failed, if it did (not shown on the pages; it's also written to the console log).</summary>
		public string? LastError => IsConfigured && caches.TryGetValue(baseUrl!, out Cache? cache) ? cache.LastError : null;

		/// <summary>
		/// The Plex library, refreshed if it's older than a few minutes. Never throws: if Plex can't be reached
		/// the last known library is used (or an empty one), so the pages work without Plex.
		/// </summary>
		public async Task<PlexLibrary> GetLibrary(CancellationToken cancel = default)
		{
			if (!IsConfigured)
				return PlexLibrary.Empty;
			Cache cache = caches.GetOrAdd(baseUrl!, _ => new Cache());
			if (DateTime.UtcNow < cache.NextRefresh)
				return cache.Library;

			await cache.Lock.WaitAsync(cancel);
			try
			{
				if (DateTime.UtcNow < cache.NextRefresh) // another page refreshed it while we waited
					return cache.Library;
				cache.Library = await ReadLibrary(cancel);
				cache.LastError = null;
				cache.NextRefresh = DateTime.UtcNow + RefreshAfter;
			}
			catch (Exception ex) when (!cancel.IsCancellationRequested)
			{
				// A timeout arrives as a cancellation too: treat it like any other failure.
				cache.LastError = ex is OperationCanceledException ? $"Plex didn't answer within {http.Timeout.TotalSeconds:0} seconds." : ex.Message;
				Console.Error.WriteLine($"Plex: couldn't read the library: {cache.LastError}");
				cache.NextRefresh = DateTime.UtcNow + RetryAfterError;
			}
			finally
			{
				cache.Lock.Release();
			}
			return cache.Library;
		}

		async Task<PlexLibrary> ReadLibrary(CancellationToken cancel)
		{
			using JsonDocument identity = await Get("/identity", cancel);
			string machineIdentifier = identity.RootElement.GetProperty("MediaContainer").GetProperty("machineIdentifier").GetString()
				?? throw new InvalidOperationException("Plex didn't say its machine identifier.");

			var byImdb = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			var byTitle = new Dictionary<string, string?>();

			using JsonDocument sections = await Get("/library/sections", cancel);
			foreach (JsonElement section in Items(sections, "Directory"))
			{
				if (Text(section, "type") != "movie")
					continue;
				string? key = Text(section, "key");
				if (key == null)
					continue;
				// includeGuids=1 adds the external IDs (imdb://tt..., tmdb://...) to every movie in one request.
				using JsonDocument movies = await Get($"/library/sections/{Uri.EscapeDataString(key)}/all?type=1&includeGuids=1", cancel);
				foreach (JsonElement movie in Items(movies, "Metadata"))
				{
					string? ratingKey = Text(movie, "ratingKey");
					if (ratingKey == null)
						continue;
					if (movie.TryGetProperty("Guid", out JsonElement guids) && guids.ValueKind == JsonValueKind.Array)
						foreach (JsonElement guid in guids.EnumerateArray())
						{
							string? id = Text(guid, "id");
							if (id != null && id.StartsWith("imdb://", StringComparison.OrdinalIgnoreCase))
								byImdb.TryAdd(id.Substring(7), ratingKey);
						}
					string? title = Text(movie, "title");
					if (title != null)
					{
						string normalized = ImportPlanner.Normalize(title);
						byTitle[normalized] = byTitle.ContainsKey(normalized) ? null : ratingKey;
					}
				}
			}
			return new PlexLibrary(machineIdentifier, byImdb, byTitle);
		}

		async Task<JsonDocument> Get(string path, CancellationToken cancel)
		{
			using var request = new HttpRequestMessage(HttpMethod.Get, baseUrl + path);
			request.Headers.Accept.ParseAdd("application/json");
			// The token goes in a header rather than the address, so it doesn't end up in logs.
			request.Headers.Add("X-Plex-Token", token);
			using HttpResponseMessage response = await http.SendAsync(request, cancel);
			if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
				throw new InvalidOperationException("Plex refused the token (401). Check the Plex:Token setting.");
			response.EnsureSuccessStatusCode();
			return JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancel));
		}

		static IEnumerable<JsonElement> Items(JsonDocument doc, string name)
		{
			if (doc.RootElement.TryGetProperty("MediaContainer", out JsonElement container)
				&& container.TryGetProperty(name, out JsonElement items) && items.ValueKind == JsonValueKind.Array)
				return items.EnumerateArray().ToList();
			return Array.Empty<JsonElement>();
		}

		// Plex sends some values as strings and others as numbers; read either as text.
		static string? Text(JsonElement element, string name)
		{
			if (!element.TryGetProperty(name, out JsonElement value))
				return null;
			return value.ValueKind switch
			{
				JsonValueKind.String => value.GetString(),
				JsonValueKind.Number => value.GetRawText(),
				_ => null
			};
		}
	}
}
