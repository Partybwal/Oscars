using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Oscars.Data
{
	/// <summary>A ceremony as read from its Wikipedia page ("98th Academy Awards").</summary>
	public class ScrapedCeremony
	{
		public int Number { get; set; }
		public string PageTitle { get; set; } = "";
		public DateTime? Date { get; set; }
		public string? Host { get; set; }
		/// <summary>Where the ceremony was held, e.g. "Dolby Theatre, Hollywood, Los Angeles, California, U.S."</summary>
		public string? Site { get; set; }
		public List<ScrapedCategory> Categories { get; } = new();
		public List<string> Warnings { get; } = new();
	}

	/// <summary>What the ceremony page shows from Wikipedia.</summary>
	public class CeremonyInfo
	{
		public string Url { get; set; } = "";
		public string? Site { get; set; }
		public string? Summary { get; set; }
	}

	public class ScrapedCategory
	{
		public string Name { get; set; } = "";
		/// <summary>The Wikipedia article the category heading links to, e.g. "Academy Award for Best Picture".
		/// It stays the same when the category is renamed, so it's used to recognise categories.</summary>
		public string? Article { get; set; }
		public List<ScrapedNomination> Nominations { get; } = new();
		public bool HasWinner => Nominations.Any(n => n.Winner);
	}

	public class ScrapedNomination
	{
		public string FilmTitle { get; set; } = "";
		/// <summary>The Wikipedia article for the film, if the title is linked.</summary>
		public string? FilmArticle { get; set; }
		/// <summary>Filled in afterwards from Wikidata, when the film has a Wikipedia article.</summary>
		public string? ImdbId { get; set; }
		public string? Nominee { get; set; }
		/// <summary>The text in brackets right after the film, e.g. "Norway" in "''Sentimental Value'' (Norway)".</summary>
		public string? Country { get; set; }
		public bool Winner { get; set; }
	}

	/// <summary>
	/// Reads Academy Awards ceremonies from English Wikipedia, plus the films' IMDb IDs from Wikidata.
	/// The pages' wikitext (the markup Wikipedia pages are written in) is parsed, not the HTML.
	/// Every ceremony page since the 1st lists the awards the same way:
	///   {{Award category|#F9EFAA|[[Academy Award for Best Picture|Best Picture]]}}
	///   * '''''[[Winning film]]'' – producers ‡'''      (winner: first, bold, ‡)
	///   ** ''[[Other film]]'' – producers               (nominee)
	/// Before the ceremony all nominees are listed as "* ..." without bold, so there's no winner yet.
	/// </summary>
	public class WikipediaImporter
	{
		private readonly HttpClient http;

		public WikipediaImporter(HttpClient http)
		{
			this.http = http;
		}

		public static string PageTitleFor(int ceremonyNumber)
		{
			return $"{ceremonyNumber}{Oscars.ordinalSuffix(ceremonyNumber)} Academy Awards";
		}

		public static string PageUrlFor(int ceremonyNumber)
		{
			return "https://en.wikipedia.org/wiki/" + Uri.EscapeDataString(PageTitleFor(ceremonyNumber).Replace(' ', '_'));
		}

		async Task<string> FetchWikitext(string title, CancellationToken cancel)
		{
			string url = "https://en.wikipedia.org/w/api.php?action=parse&prop=wikitext&format=json&formatversion=2&redirects=1&page="
				+ Uri.EscapeDataString(title);
			using JsonDocument doc = JsonDocument.Parse(await http.GetStringAsync(url, cancel));
			if (doc.RootElement.TryGetProperty("error", out JsonElement error))
			{
				string code = error.GetProperty("code").GetString() ?? "";
				if (code == "missingtitle")
					throw new InvalidOperationException($"Wikipedia has no page called \"{title}\" (yet).");
				throw new InvalidOperationException($"Wikipedia answered: {error.GetProperty("info").GetString()}");
			}
			return doc.RootElement.GetProperty("parse").GetProperty("wikitext").GetString() ?? "";
		}

		private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, (DateTime Fetched, CeremonyInfo Info)> infoCache = new();

		/// <summary>
		/// The venue and the first paragraph of a ceremony's Wikipedia article, for the ceremony page.
		/// Kept in memory for a day. Throws if Wikipedia can't be reached or has no page for it.
		/// </summary>
		public async Task<CeremonyInfo> FetchCeremonyInfo(int ceremonyNumber, CancellationToken cancel = default)
		{
			if (infoCache.TryGetValue(ceremonyNumber, out var cached) && DateTime.UtcNow - cached.Fetched < TimeSpan.FromDays(1))
				return cached.Info;

			string title = PageTitleFor(ceremonyNumber);
			var info = new CeremonyInfo { Url = PageUrlFor(ceremonyNumber) };
			info.Site = Parse(await FetchWikitext(title, cancel), ceremonyNumber).Site;
			try
			{
				string url = "https://en.wikipedia.org/api/rest_v1/page/summary/" + Uri.EscapeDataString(title.Replace(' ', '_'));
				using JsonDocument doc = JsonDocument.Parse(await http.GetStringAsync(url, cancel));
				if (doc.RootElement.TryGetProperty("extract", out JsonElement extract))
					info.Summary = extract.GetString();
			}
			catch (Exception ex) when (ex is not OperationCanceledException)
			{
				// The venue and link are still worth showing without the summary.
			}
			infoCache[ceremonyNumber] = (DateTime.UtcNow, info);
			return info;
		}

		public async Task<ScrapedCeremony> FetchCeremony(int ceremonyNumber, CancellationToken cancel = default)
		{
			string title = PageTitleFor(ceremonyNumber);
			string wikitext = await FetchWikitext(title, cancel);

			ScrapedCeremony ceremony = Parse(wikitext, ceremonyNumber);
			ceremony.PageTitle = title;

			try
			{
				await ResolveCategoryArticles(ceremony, cancel);
			}
			catch (Exception ex) when (ex is not OperationCanceledException)
			{
				ceremony.Warnings.Add($"Couldn't check where the category headings link to ({ex.Message}). Categories are matched on their names only.");
			}
			UseCountryForInternationalFeature(ceremony);

			try
			{
				await AddImdbIds(ceremony, cancel);
			}
			catch (Exception ex) when (ex is not OperationCanceledException)
			{
				ceremony.Warnings.Add($"Couldn't look up IMDb IDs on Wikidata ({ex.Message}). Films are matched on title only.");
			}
			return ceremony;
		}

		// ---------------------------------------------------------------- Parsing

		static readonly Regex RefRegex = new(@"<ref[^>/]*/>|<ref[^>]*>.*?</ref>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
		static readonly Regex CommentRegex = new(@"<!--.*?-->", RegexOptions.Singleline);
		// The colour is usually "#F9EFAA", but some pages use a template: {{Award category|{{Academy Awards/color}}|...}}
		static readonly Regex CategoryRegex = new(@"\{\{\s*Award ?category\s*\|(?:[^|{}]|\{\{[^{}]*\}\})*\|", RegexOptions.IgnoreCase);
		static readonly Regex WinnerMarkRegex = new(@"‡|\{\{\s*double[ -]dagger\s*\}\}", RegexOptions.IgnoreCase);
		static readonly Regex ItalicRegex = new(@"''(.+?)''");
		static readonly Regex DashRegex = new(@"\s*(?:–|—|\{\{\s*[nm]dash\s*\}\})\s*", RegexOptions.IgnoreCase);
		static readonly Regex SingleLinkRegex = new(@"^\s*\[\[([^\[\]|]+)(?:\|[^\[\]]*)?\]\]\s*$");
		static readonly Regex MonthDayYearRegex = new(@"(January|February|March|April|May|June|July|August|September|October|November|December)\s+\d{1,2},\s*\d{4}");
		static readonly Regex StartDateRegex = new(@"\{\{\s*start date\s*\|\s*(\d{4})\s*\|\s*(\d{1,2})\s*\|\s*(\d{1,2})", RegexOptions.IgnoreCase);

		public static ScrapedCeremony Parse(string wikitext, int ceremonyNumber)
		{
			var ceremony = new ScrapedCeremony { Number = ceremonyNumber };
			string text = RefRegex.Replace(CommentRegex.Replace(wikitext, ""), "").Replace("\r", "");

			ParseInfobox(text, ceremony);

			MatchCollection categoryMatches = CategoryRegex.Matches(text);
			if (categoryMatches.Count == 0)
			{
				ceremony.Warnings.Add("Couldn't find the list of nominations on the page.");
				return ceremony;
			}

			foreach (Match match in categoryMatches)
			{
				int titleEnd = text.IndexOf("}}", match.Index + match.Length, StringComparison.Ordinal);
				if (titleEnd < 0)
					continue;
				string rawTitle = text.Substring(match.Index + match.Length, titleEnd - (match.Index + match.Length));
				var category = new ScrapedCategory
				{
					Name = CleanWikiText(rawTitle),
					Article = LinkTarget(rawTitle)
				};

				// The nominees are the "*" lines after the heading, up to the next table cell.
				int lineStart = text.IndexOf('\n', titleEnd);
				while (lineStart >= 0 && lineStart < text.Length - 1)
				{
					int lineEnd = text.IndexOf('\n', lineStart + 1);
					string line = (lineEnd < 0 ? text.Substring(lineStart + 1) : text.Substring(lineStart + 1, lineEnd - lineStart - 1)).TrimEnd();
					string trimmed = line.TrimStart();
					if (trimmed.StartsWith("|") || trimmed.StartsWith("{|") || trimmed.StartsWith("!") || trimmed.StartsWith("==")
						|| CategoryRegex.IsMatch(trimmed))
						break;
					if (trimmed.StartsWith("*"))
					{
						ScrapedNomination? nomination = ParseNominationLine(trimmed, out string? problem);
						if (nomination != null)
							category.Nominations.Add(nomination);
						else
							ceremony.Warnings.Add($"{category.Name}: skipped \"{CleanWikiText(trimmed.TrimStart('*'))}\" ({problem}).");
					}
					lineStart = lineEnd;
				}

				if (category.Nominations.Count > 0)
					ceremony.Categories.Add(category);
			}
			return ceremony;
		}

		static void ParseInfobox(string text, ScrapedCeremony ceremony)
		{
			int start = text.IndexOf("{{Infobox", StringComparison.OrdinalIgnoreCase);
			if (start < 0)
			{
				ceremony.Warnings.Add("The page has no info box, so the date and host are missing.");
				return;
			}
			// Find the end of the infobox by counting {{ }}.
			int depth = 0, end = start;
			for (int i = start; i < text.Length - 1; i++)
			{
				if (text[i] == '{' && text[i + 1] == '{') { depth++; i++; }
				else if (text[i] == '}' && text[i + 1] == '}') { depth--; i++; if (depth == 0) { end = i + 1; break; } }
			}
			string infobox = text.Substring(start, Math.Max(0, end - start));

			// "| name = value", where a value can continue over several lines (e.g. {{plainlist|...}}).
			var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			string? current = null;
			foreach (string line in infobox.Split('\n').Skip(1))
			{
				Match m = Regex.Match(line, @"^\s*\|\s*([\w ]+?)\s*=(.*)$");
				if (m.Success)
				{
					current = m.Groups[1].Value;
					values[current] = m.Groups[2].Value;
				}
				else if (current != null)
					values[current] += "\n" + line;
			}

			if (values.TryGetValue("date", out string? date))
				ceremony.Date = ParseDate(date);
			if (ceremony.Date == null)
				ceremony.Warnings.Add("Couldn't read the ceremony date from the page.");

			if (values.TryGetValue("site", out string? site))
			{
				string cleaned = Regex.Replace(CleanWikiText(site), @",(\s*,)+", ",").Trim(' ', ',');
				if (cleaned.Length > 0)
					ceremony.Site = Truncate(cleaned, 255);
			}

			if (values.TryGetValue("host", out string? host))
			{
				// Lists of hosts come as "* name" lines or separated by <br>.
				host = Regex.Replace(host, @"\n\s*\*\s*", "<br>");
				string cleaned = CleanWikiText(host).Trim(' ', ',');
				cleaned = Regex.Replace(cleaned, @"\s*,\s*(,\s*)+", ", ");
				cleaned = Regex.Replace(cleaned, @",\s+and\s+", " and ");
				if (cleaned.Length > 0 && !Regex.IsMatch(cleaned, @"^(no host|none)$", RegexOptions.IgnoreCase))
					ceremony.Host = Truncate(cleaned, 255);
			}
		}

		static DateTime? ParseDate(string value)
		{
			Match m = StartDateRegex.Match(value);
			if (m.Success)
				return new DateTime(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value));
			m = MonthDayYearRegex.Match(CleanWikiText(value));
			if (m.Success && DateTime.TryParse(m.Value, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime parsed))
				return parsed;
			return null;
		}

		public static ScrapedNomination? ParseNominationLine(string line, out string? problem)
		{
			problem = null;
			int level = 0;
			while (level < line.Length && line[level] == '*')
				level++;
			string content = line.Substring(level).Replace("&nbsp;", " ");

			bool hasWinnerMark = WinnerMarkRegex.IsMatch(content);
			bool isBold = content.TrimStart().StartsWith("'''");
			content = WinnerMarkRegex.Replace(content, "");
			// Remove bold. '''''Film'' – x''' (bold + italic) becomes ''Film'' – x.
			content = content.Replace("'''", "");

			// The film is the first text in italics.
			Match film = ItalicRegex.Match(content);
			if (!film.Success || CleanWikiText(film.Groups[1].Value).Length == 0)
			{
				problem = "no film";
				return null;
			}

			var nomination = new ScrapedNomination
			{
				FilmTitle = Truncate(CleanWikiText(film.Groups[1].Value), 255),
				FilmArticle = LinkTarget(film.Groups[1].Value),
				// Winners are the top-level "*" entries in bold or marked ‡. Before the ceremony every
				// nominee is a plain top-level "*" entry, so nobody is a winner.
				Winner = level == 1 && (isBold || hasWinnerMark)
			};

			string before = content.Substring(0, film.Index);
			string after = content.Substring(film.Index + film.Length);

			if (CleanWikiText(before).Length == 0)
			{
				// "''Film'' – people" (most categories)
				Match dash = DashRegex.Match(after);
				nomination.Nominee = dash.Success ? CleanPeople(after.Substring(dash.Index + dash.Length)) : null;
				// "''Film'' (Norway) in Norwegian – directed by ..." (international feature)
				Match country = Regex.Match(CleanWikiText(after), @"^\(([^()]+)\)");
				if (country.Success)
					nomination.Country = country.Groups[1].Value.Trim();
			}
			else
			{
				Match dash = DashRegex.Match(before);
				if (dash.Success)
				{
					// "Person – ''Film'' as Role" (acting, directing)
					nomination.Nominee = CleanWikiText(before.Substring(0, dash.Index));
				}
				else
				{
					// "\"Song\" from ''Film'' – Music and lyrics by people" (songs)
					string song = CleanWikiText(Regex.Replace(before, @"\s+from\s*$", ""));
					Match afterDash = DashRegex.Match(after);
					string people = afterDash.Success ? CleanPeople(after.Substring(afterDash.Index + afterDash.Length)) : "";
					nomination.Nominee = people.Length > 0 ? $"{song} – {people}" : song;
				}
			}

			if (string.IsNullOrWhiteSpace(nomination.Nominee))
				nomination.Nominee = null;
			else
				nomination.Nominee = Truncate(nomination.Nominee, 255);
			return nomination;
		}

		/// <summary>
		/// For International Feature Film (called Foreign Language Film until 2019) the nominee is the country,
		/// like in the hand-entered data, rather than the director. Run after the category links are resolved.
		/// </summary>
		public static void UseCountryForInternationalFeature(ScrapedCeremony ceremony)
		{
			foreach (ScrapedCategory category in ceremony.Categories)
			{
				bool international = string.Equals(category.Article, "Academy Award for Best International Feature Film", StringComparison.OrdinalIgnoreCase)
					|| Regex.IsMatch(category.Name, @"International Feature|Foreign Language", RegexOptions.IgnoreCase);
				if (!international)
					continue;
				foreach (ScrapedNomination nomination in category.Nominations)
					if (!string.IsNullOrWhiteSpace(nomination.Country))
						nomination.Nominee = nomination.Country;
			}
		}

		/// <summary>
		/// Tidies the people part of a nomination, e.g.
		/// "Paul Thomas Anderson; based on the novel ''Vineland'' by Thomas Pynchon" → "Paul Thomas Anderson",
		/// "Production Design: Tamara Deverell; Set Decoration: Shane Vieau" → "Tamara Deverell, Shane Vieau",
		/// "A, B, and C, producers" → "A, B and C".
		/// </summary>
		static string CleanPeople(string raw)
		{
			string text = CleanWikiText(raw);
			var parts = new List<string>();
			foreach (string piece in text.Split(';'))
			{
				string part = piece.Trim();
				if (part.Length == 0 || part.StartsWith("based on", StringComparison.OrdinalIgnoreCase))
					continue;
				part = Regex.Replace(part, @"^[A-Za-z][A-Za-z ]{2,40}:\s+", "");
				part = Regex.Replace(part, @"^(music and lyrics|music|lyrics|directed|screenplay|written)\s+by\s+|^in collaboration with\s+", "", RegexOptions.IgnoreCase);
				part = Regex.Replace(part, @",?\s+producers?$", "", RegexOptions.IgnoreCase);
				if (part.Length > 0)
					parts.Add(part);
			}
			return JoinNames(string.Join(", ", parts));
		}

		/// <summary>
		/// Splits a list of names and writes it as "A, B and C", like the hand-entered data, leaving out repeats
		/// ("Music by Nick Cave and Bryce Dessner; lyrics by Nick Cave" → "Nick Cave and Bryce Dessner").
		/// </summary>
		static string JoinNames(string text)
		{
			var names = new List<string>();
			foreach (string piece in Regex.Split(text, @"\s*,\s*(?:and\s+)?|\s+and\s+|\s+&\s+"))
			{
				string name = piece.Trim();
				if (name.Length == 0)
					continue;
				if (names.Count > 0 && Regex.IsMatch(name, @"^(Jr|Sr|II|III|IV)\.?$"))
					names[^1] += ", " + name; // "Sammy Davis, Jr." is one name
				else if (!names.Contains(name, StringComparer.OrdinalIgnoreCase))
					names.Add(name);
			}
			return names.Count <= 1 ? string.Join("", names) : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1];
		}

		/// <summary>"[[Target|Text]]" or "[[Target]]" → Target, when the text is just one link; otherwise null.</summary>
		static string? LinkTarget(string raw)
		{
			Match m = SingleLinkRegex.Match(raw.Replace("'''", "").Replace("''", ""));
			if (!m.Success)
				return null;
			string target = m.Groups[1].Value;
			int hash = target.IndexOf('#');
			if (hash >= 0)
				target = target.Substring(0, hash);
			target = target.Replace('_', ' ').Trim();
			return target.Length == 0 ? null : target;
		}

		static readonly Regex InnerLinkRegex = new(@"\[\[([^\[\]{}]*)\]\]");
		static readonly Regex InnerTemplateRegex = new(@"\{\{([^{}\[\]]*)\}\}");

		/// <summary>Turns wikitext into plain text: links become their text, formatting and most templates are removed.</summary>
		public static string CleanWikiText(string raw)
		{
			string s = Regex.Replace(raw, @"<br\s*/?>", ", ", RegexOptions.IgnoreCase);
			s = Regex.Replace(s, @"<small>.*?</small>", "", RegexOptions.IgnoreCase | RegexOptions.Singleline);

			// Links and templates can be nested in each other, so resolve the innermost ones until nothing changes.
			string previous;
			do
			{
				previous = s;
				s = InnerLinkRegex.Replace(s, m =>
				{
					string inner = m.Groups[1].Value;
					if (Regex.IsMatch(inner, @"^\s*(File|Image|Category):", RegexOptions.IgnoreCase))
						return "";
					int pipe = inner.IndexOf('|');
					return pipe >= 0 ? inner.Substring(pipe + 1) : inner;
				});
				s = InnerTemplateRegex.Replace(s, m => TemplateText(m.Groups[1].Value));
			} while (s != previous);

			s = s.Replace("'''", "").Replace("''", "");
			s = Regex.Replace(s, @"<[^>]+>", "");
			s = WebUtility.HtmlDecode(s).Replace(' ', ' ');
			s = Regex.Replace(s, @"\s+", " ").Trim();
			s = Regex.Replace(s, @"\s+,", ",");
			return s;
		}

		static string TemplateText(string content)
		{
			string[] parts = content.Split('|');
			string name = parts[0].Trim().ToLowerInvariant();
			string[] args = parts.Skip(1).Where(p => !p.Contains('=')).Select(p => p.Trim()).ToArray();
			switch (name)
			{
				case "ndash": return "–";
				case "mdash": return "—";
				case "nbsp": return " ";
				case "abbr":
				case "ill":
				case "interlanguage link":
				case "nowrap":
				case "nobr":
				case "small":
					return args.Length > 0 ? args[0] : "";
				case "lang":
					return args.Length > 1 ? args[1] : "";
				case "sortname":
					return args.Length > 1 ? args[0] + " " + args[1] : string.Join(" ", args);
				case "plainlist":
				case "plain list":
				case "ubl":
				case "unbulleted list":
				case "flatlist":
				case "hlist":
					return string.Join(", ", args.Select(a => Regex.Replace(a, @"^\s*\*\s*", "").Replace("\n*", ",")));
				default:
					return ""; // citation needed, dagger, efn, ...
			}
		}

		static string Truncate(string s, int max)
		{
			return s.Length <= max ? s : s.Substring(0, max - 1) + "…";
		}

		// ---------------------------------------------------------------- Following links

		/// <summary>
		/// Asks Wikipedia where each linked title really leads. Links are often shortcuts (redirects):
		/// [[Best Actor in a Leading Role]] leads to "Academy Award for Best Actor". Returns, for each title
		/// that exists, the final article and its Wikidata item (Q-number), if it has one.
		/// </summary>
		async Task<Dictionary<string, (string Article, string? WikidataItem)>> LookUpPages(IEnumerable<string> titles, CancellationToken cancel)
		{
			var result = new Dictionary<string, (string, string?)>(StringComparer.OrdinalIgnoreCase);
			foreach (string[] batch in titles.Distinct(StringComparer.OrdinalIgnoreCase).Chunk(50))
			{
				string url = "https://en.wikipedia.org/w/api.php?action=query&prop=pageprops&ppprop=wikibase_item&redirects=1&format=json&formatversion=2&titles="
					+ Uri.EscapeDataString(string.Join("|", batch));
				using JsonDocument doc = JsonDocument.Parse(await http.GetStringAsync(url, cancel));
				JsonElement query = doc.RootElement.GetProperty("query");

				// The API normalises titles and follows redirects, and says what each requested title became.
				var renamed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
				foreach (string list in new[] { "normalized", "redirects" })
					if (query.TryGetProperty(list, out JsonElement items))
						foreach (JsonElement item in items.EnumerateArray())
							renamed[item.GetProperty("from").GetString()!] = item.GetProperty("to").GetString()!;

				var itemByPage = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
				foreach (JsonElement page in query.GetProperty("pages").EnumerateArray())
				{
					if (page.TryGetProperty("missing", out _) || page.TryGetProperty("invalid", out _))
						continue;
					string? qid = page.TryGetProperty("pageprops", out JsonElement props) && props.TryGetProperty("wikibase_item", out JsonElement q) ? q.GetString() : null;
					itemByPage[page.GetProperty("title").GetString()!] = qid;
				}

				foreach (string requested in batch)
				{
					string title = requested;
					for (int i = 0; i < 3 && renamed.TryGetValue(title, out string? to); i++)
						title = to; // normalized, then redirected
					if (itemByPage.TryGetValue(title, out string? item))
						result[requested] = (title, item);
				}
			}
			return result;
		}

		/// <summary>Replaces each category heading's link with the article it really leads to, so that
		/// shortcut links like [[Best Actor in a Leading Role]] are recognised as Best Actor.</summary>
		async Task ResolveCategoryArticles(ScrapedCeremony ceremony, CancellationToken cancel)
		{
			List<ScrapedCategory> linked = ceremony.Categories.Where(c => c.Article != null).ToList();
			if (linked.Count == 0)
				return;
			var pages = await LookUpPages(linked.Select(c => c.Article!), cancel);
			foreach (ScrapedCategory category in linked)
				if (pages.TryGetValue(category.Article!, out var page))
					category.Article = page.Article;
		}

		// ---------------------------------------------------------------- IMDb IDs via Wikidata

		/// <summary>
		/// Looks up each linked film's Wikidata item through the Wikipedia API, then the items' IMDb IDs
		/// (Wikidata property P345) with one query to the Wikidata query service.
		/// </summary>
		async Task AddImdbIds(ScrapedCeremony ceremony, CancellationToken cancel)
		{
			List<ScrapedNomination> linked = ceremony.Categories.SelectMany(c => c.Nominations).Where(n => n.FilmArticle != null).ToList();
			if (linked.Count == 0)
				return;

			var itemByArticle = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			foreach (var (article, page) in await LookUpPages(linked.Select(n => n.FilmArticle!), cancel))
				if (page.WikidataItem != null)
					itemByArticle[article] = page.WikidataItem;
			if (itemByArticle.Count == 0)
				return;

			// Wikidata item → IMDb ID
			string values = string.Join(" ", itemByArticle.Values.Distinct().Select(q => "wd:" + q));
			string sparql = $"SELECT ?item ?imdb WHERE {{ VALUES ?item {{ {values} }} ?item wdt:P345 ?imdb . }}";
			using var request = new HttpRequestMessage(HttpMethod.Post, "https://query.wikidata.org/sparql")
			{
				Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["query"] = sparql })
			};
			request.Headers.Accept.ParseAdd("application/sparql-results+json");
			using HttpResponseMessage response = await http.SendAsync(request, cancel);
			response.EnsureSuccessStatusCode();
			using JsonDocument result = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancel));

			var imdbByItem = new Dictionary<string, string>();
			foreach (JsonElement row in result.RootElement.GetProperty("results").GetProperty("bindings").EnumerateArray())
			{
				string item = row.GetProperty("item").GetProperty("value").GetString()!.Split('/').Last();
				string imdb = row.GetProperty("imdb").GetProperty("value").GetString()!;
				if (imdb.StartsWith("tt") && !imdbByItem.ContainsKey(item))
					imdbByItem[item] = imdb;
			}

			foreach (ScrapedNomination nomination in linked)
				if (itemByArticle.TryGetValue(nomination.FilmArticle!, out string? item) && imdbByItem.TryGetValue(item, out string? imdb))
					nomination.ImdbId = imdb;
		}
	}
}
