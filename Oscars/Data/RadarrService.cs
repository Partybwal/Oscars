using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Oscars.Data
{
	/// <summary>A film to send to Radarr.</summary>
	public record RadarrFilm(string? ImdbId, string Title);

	/// <summary>What happened when films were sent to Radarr.</summary>
	public class RadarrReport
	{
		public List<string> Added { get; } = new();
		public List<string> AlreadyInRadarr { get; } = new();
		public List<string> OnPlex { get; } = new();
		public List<string> NotFound { get; } = new();      // Radarr's movie database doesn't know the IMDb ID
		public List<string> NoImdbId { get; } = new();
		public List<string> Failed { get; } = new();        // "Title: reason"
		/// <summary>Set when nothing could be done at all, e.g. a wrong setting. Explains what to fix.</summary>
		public string? Problem { get; set; }

		public string Summary
		{
			get
			{
				if (Problem != null)
					return Problem;
				var parts = new List<string> { $"{Added.Count} added (Radarr is searching for them)" };
				if (AlreadyInRadarr.Count > 0) parts.Add($"{AlreadyInRadarr.Count} already in Radarr");
				if (OnPlex.Count > 0) parts.Add($"{OnPlex.Count} already on Plex");
				if (NotFound.Count > 0) parts.Add($"{NotFound.Count} not found by Radarr");
				if (NoImdbId.Count > 0) parts.Add($"{NoImdbId.Count} without IMDb ID");
				if (Failed.Count > 0) parts.Add($"{Failed.Count} failed");
				return string.Join(", ", parts) + ".";
			}
		}

		public bool HasProblems => Problem != null || Failed.Count > 0 || NotFound.Count > 0 || NoImdbId.Count > 0;
	}

	/// <summary>
	/// Adds films to Radarr, which then searches for them straight away. Needs these settings (user secrets
	/// locally; environment variables Radarr__Url etc. in Docker):
	///   Radarr:Url            e.g. http://192.168.68.101:7878
	///   Radarr:ApiKey         Radarr › Settings › General › API Key
	///   Radarr:QualityProfile the name of a quality profile, e.g. "HD-1080p"
	///   Radarr:RootFolder     a root folder path as Radarr shows it, e.g. "/movies"
	/// If a setting is missing or wrong, the report says so and lists the profiles and folders Radarr has.
	/// Films already in Radarr or on our Plex server are skipped.
	/// </summary>
	public class RadarrService
	{
		private readonly HttpClient http;
		private readonly PlexService plex;
		private readonly string? baseUrl;
		private readonly string? apiKey;
		private readonly string? qualityProfileName;
		private readonly string? rootFolderSetting;

		public RadarrService(HttpClient http, IConfiguration configuration, PlexService plex)
		{
			this.http = http;
			this.plex = plex;
			baseUrl = configuration["Radarr:Url"]?.TrimEnd('/');
			apiKey = configuration["Radarr:ApiKey"];
			qualityProfileName = configuration["Radarr:QualityProfile"];
			rootFolderSetting = configuration["Radarr:RootFolder"];
		}

		/// <summary>Without an address and API key there are no Radarr buttons.</summary>
		public bool IsConfigured => !string.IsNullOrWhiteSpace(baseUrl) && !string.IsNullOrWhiteSpace(apiKey);

		public async Task<RadarrReport> AddFilms(IEnumerable<RadarrFilm> films, CancellationToken cancel = default)
		{
			var report = new RadarrReport();
			if (!IsConfigured)
			{
				report.Problem = "Radarr isn't set up: the settings Radarr:Url and Radarr:ApiKey are missing.";
				return report;
			}

			// One entry per film (a film is nominated in several categories).
			var unique = films.GroupBy(f => string.IsNullOrWhiteSpace(f.ImdbId) ? "title:" + f.Title : f.ImdbId!.Trim(), StringComparer.OrdinalIgnoreCase)
				.Select(g => g.First()).ToList();

			try
			{
				(int profileId, string rootFolder) = await ResolveSettings(report, cancel);
				if (report.Problem != null)
					return report;

				// What Radarr has already, by IMDb and TMDB ID.
				var inRadarrImdb = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
				var inRadarrTmdb = new HashSet<long>();
				using (JsonDocument all = await Get("/api/v3/movie", cancel))
					foreach (JsonElement movie in all.RootElement.EnumerateArray())
					{
						if (Text(movie, "imdbId") is string imdb && imdb.Length > 0)
							inRadarrImdb.Add(imdb);
						if (movie.TryGetProperty("tmdbId", out JsonElement tmdb) && tmdb.TryGetInt64(out long id))
							inRadarrTmdb.Add(id);
					}

				PlexLibrary plexLibrary = await plex.GetLibrary(cancel);

				foreach (RadarrFilm film in unique)
				{
					string? imdbId = film.ImdbId?.Trim();
					if (string.IsNullOrEmpty(imdbId))
					{
						report.NoImdbId.Add(film.Title);
						continue;
					}
					if (plexLibrary.LinkFor(imdbId, film.Title) != null)
					{
						report.OnPlex.Add(film.Title);
						continue;
					}
					if (inRadarrImdb.Contains(imdbId))
					{
						report.AlreadyInRadarr.Add(film.Title);
						continue;
					}
					try
					{
						await AddFilm(film, imdbId, profileId, rootFolder, inRadarrTmdb, report, cancel);
					}
					catch (Exception ex) when (!cancel.IsCancellationRequested)
					{
						report.Failed.Add($"{film.Title}: {(ex is OperationCanceledException ? "Radarr didn't answer in time" : ex.Message)}");
					}
				}
			}
			catch (HttpRequestException ex)
			{
				report.Problem = $"Couldn't reach Radarr at {baseUrl} ({ex.Message}).";
			}
			catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
			{
				// HttpClient's time limit ran out.
				report.Problem = $"Radarr at {baseUrl} didn't answer within {http.Timeout.TotalSeconds:0} seconds.";
			}
			catch (Exception ex) when (ex is not OperationCanceledException)
			{
				report.Problem = $"Radarr: {ex.Message}";
			}
			return report;
		}

		async Task AddFilm(RadarrFilm film, string imdbId, int profileId, string rootFolder, HashSet<long> inRadarrTmdb, RadarrReport report, CancellationToken cancel)
		{
			// Radarr looks the film up in its movie database (TMDB) by IMDb ID.
			JsonNode? lookup = JsonNode.Parse(await GetText("/api/v3/movie/lookup?term=" + Uri.EscapeDataString("imdb:" + imdbId), cancel));
			JsonObject? movie = lookup?.AsArray().OfType<JsonObject>()
				.FirstOrDefault(m => string.Equals((string?)m["imdbId"], imdbId, StringComparison.OrdinalIgnoreCase))
				?? lookup?.AsArray().OfType<JsonObject>().FirstOrDefault();
			if (movie == null || movie["tmdbId"] == null)
			{
				report.NotFound.Add(film.Title);
				return;
			}
			long tmdbId = movie["tmdbId"]!.GetValue<long>();
			if (inRadarrTmdb.Contains(tmdbId))
			{
				report.AlreadyInRadarr.Add(film.Title);
				return;
			}

			// Add it as Radarr's own add-movie dialog does: the looked-up movie plus our choices.
			movie["qualityProfileId"] = profileId;
			movie["rootFolderPath"] = rootFolder;
			movie["monitored"] = true;
			movie["minimumAvailability"] = "released";
			movie["addOptions"] = new JsonObject { ["searchForMovie"] = true, ["monitor"] = "movieOnly" };
			movie.Remove("id");

			using var request = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/api/v3/movie")
			{
				Content = new StringContent(movie.ToJsonString(), Encoding.UTF8, "application/json")
			};
			request.Headers.Add("X-Api-Key", apiKey);
			using HttpResponseMessage response = await http.SendAsync(request, cancel);
			string body = await response.Content.ReadAsStringAsync(cancel);
			if (response.IsSuccessStatusCode)
			{
				report.Added.Add(film.Title);
				inRadarrTmdb.Add(tmdbId);
			}
			else if (response.StatusCode == HttpStatusCode.BadRequest && body.Contains("already", StringComparison.OrdinalIgnoreCase))
				report.AlreadyInRadarr.Add(film.Title);
			else
				report.Failed.Add($"{film.Title}: Radarr answered {(int)response.StatusCode} {Shorten(body)}");
		}

		/// <summary>
		/// Finds the quality profile and root folder from the settings. When one is missing or doesn't match,
		/// report.Problem says so and lists what Radarr has, so the right value can be copied into the settings.
		/// With only one root folder, or only one profile, that one is used without a setting.
		/// </summary>
		async Task<(int ProfileId, string RootFolder)> ResolveSettings(RadarrReport report, CancellationToken cancel)
		{
			var profiles = new List<(int Id, string Name)>();
			using (JsonDocument doc = await Get("/api/v3/qualityprofile", cancel))
				foreach (JsonElement p in doc.RootElement.EnumerateArray())
					if (p.TryGetProperty("id", out JsonElement id) && Text(p, "name") is string name)
						profiles.Add((id.GetInt32(), name));

			var folders = new List<string>();
			using (JsonDocument doc = await Get("/api/v3/rootfolder", cancel))
				foreach (JsonElement f in doc.RootElement.EnumerateArray())
					if (Text(f, "path") is string path)
						folders.Add(path);

			var problems = new List<string>();

			(int Id, string Name)? profile = null;
			if (!string.IsNullOrWhiteSpace(qualityProfileName))
				profile = profiles.Where(p => string.Equals(p.Name, qualityProfileName.Trim(), StringComparison.OrdinalIgnoreCase))
					.Select(p => ((int Id, string Name)?)p).FirstOrDefault();
			else if (profiles.Count == 1)
				profile = profiles[0];
			if (profile == null)
				problems.Add((string.IsNullOrWhiteSpace(qualityProfileName)
					? "Set Radarr:QualityProfile to one of your quality profiles: "
					: $"Radarr has no quality profile called \"{qualityProfileName}\". Yours are: ")
					+ string.Join(", ", profiles.Select(p => $"\"{p.Name}\"")) + ".");

			string? folder = null;
			if (!string.IsNullOrWhiteSpace(rootFolderSetting))
				folder = folders.FirstOrDefault(f => string.Equals(f.TrimEnd('/', '\\'), rootFolderSetting.Trim().TrimEnd('/', '\\'), StringComparison.Ordinal));
			else if (folders.Count == 1)
				folder = folders[0];
			if (folder == null)
				problems.Add(folders.Count == 0
					? "Radarr has no root folders: add one in Radarr under Settings › Media Management › Root Folders."
					: (string.IsNullOrWhiteSpace(rootFolderSetting)
						? "Set Radarr:RootFolder to one of your root folders: "
						: $"Radarr has no root folder \"{rootFolderSetting}\". Yours are: ")
					  + string.Join(", ", folders.Select(f => $"\"{f}\"")) + ".");

			if (problems.Count > 0)
			{
				report.Problem = "Radarr isn't fully set up. " + string.Join(" ", problems);
				return (0, "");
			}
			return (profile!.Value.Id, folder!);
		}

		async Task<JsonDocument> Get(string path, CancellationToken cancel) => JsonDocument.Parse(await GetText(path, cancel));

		async Task<string> GetText(string path, CancellationToken cancel)
		{
			using var request = new HttpRequestMessage(HttpMethod.Get, baseUrl + path);
			request.Headers.Add("X-Api-Key", apiKey);
			using HttpResponseMessage response = await http.SendAsync(request, cancel);
			if (response.StatusCode == HttpStatusCode.Unauthorized)
				throw new InvalidOperationException("Radarr refused the API key (401). Check the Radarr:ApiKey setting.");
			response.EnsureSuccessStatusCode();
			return await response.Content.ReadAsStringAsync(cancel);
		}

		static string? Text(JsonElement element, string name) =>
			element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

		static string Shorten(string s) => s.Length <= 200 ? s : s.Substring(0, 200) + "…";
	}
}
