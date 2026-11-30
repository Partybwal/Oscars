using System.Globalization;
using System.Text;

namespace Oscars.Data
{
	// What's already in the database, as far as an import needs to know.
	public record ExistingCategory(int Id, string Name, int? SortIndex);
	public record ExistingMovie(int Id, string Title, string? ImdbId)
	{
		// An empty ImdbId means the same as NULL: no IMDb ID yet.
		public string? ImdbId { get; init; } = string.IsNullOrWhiteSpace(ImdbId) ? null : ImdbId.Trim();
	}
	public record ExistingNomination(int Id, int MovieId, int CategoryId, string? Nominee, bool Winner);

	public class ImportContext
	{
		public bool CeremonyExists { get; set; }
		public DateTime? CeremonyDate { get; set; }
		public string? CeremonyHost { get; set; }
		public List<ExistingCategory> Categories { get; } = new();
		public List<ExistingMovie> Movies { get; } = new();
		/// <summary>Which ceremonies each movie has nominations in.</summary>
		public Dictionary<int, HashSet<int>> MovieCeremonies { get; } = new();
		/// <summary>The nominations already saved for the ceremony being imported.</summary>
		public List<ExistingNomination> Nominations { get; } = new();
	}

	// ---------------------------------------------------------------- The plan shown in the preview

	public class PlannedCategory
	{
		public int? ExistingId { get; set; }           // null: a new category
		public string Name { get; set; } = "";
		public int SortIndex { get; set; }
		public int NewId { get; set; }                 // set when it's saved
		public int Id => ExistingId ?? NewId;
		public List<PlannedNomination> Nominations { get; } = new();
	}

	public class PlannedMovie
	{
		public int? ExistingId { get; set; }           // null: a new movie
		public string Title { get; set; } = "";
		public string? ImdbId { get; set; }
		public bool AddImdbId { get; set; }            // existing movie that gets its IMDb ID filled in
		public int NewId { get; set; }
		public int Id => ExistingId ?? NewId;
	}

	public enum NominationAction { Add, UpdateWinner, Unchanged }

	public class PlannedNomination
	{
		public PlannedMovie Movie { get; set; } = null!;
		public string? Nominee { get; set; }
		public bool Winner { get; set; }
		public NominationAction Action { get; set; }
		public int? ExistingId { get; set; }
		public string? ExistingNominee { get; set; }   // shown when it differs from Wikipedia's text
		public bool FillNominee { get; set; }          // the saved nominee is empty: fill it in from Wikipedia
	}

	public class ImportPlan
	{
		public int CeremonyId { get; set; }
		public bool CeremonyExists { get; set; }
		public DateTime? Date { get; set; }
		public string? Host { get; set; }
		public DateTime? ExistingDate { get; set; }
		public string? ExistingHost { get; set; }
		public List<PlannedCategory> Categories { get; } = new();
		public List<PlannedMovie> Movies { get; } = new();
		/// <summary>Nominations in the database that aren't on the Wikipedia page. They're left alone.</summary>
		public List<string> NotOnWikipedia { get; } = new();
		public List<string> Warnings { get; } = new();

		public IEnumerable<PlannedNomination> AllNominations => Categories.SelectMany(c => c.Nominations);
		public int NewCategoryCount => Categories.Count(c => c.ExistingId == null);
		public int NewMovieCount => Movies.Count(m => m.ExistingId == null);
		public int ImdbIdsAdded => Movies.Count(m => m.AddImdbId);
		public int NominationsToAdd => AllNominations.Count(n => n.Action == NominationAction.Add);
		public int WinnersToUpdate => AllNominations.Count(n => n.Action == NominationAction.UpdateWinner);
		public int NomineesToFill => AllNominations.Count(n => n.FillNominee);
		public bool HasChanges => !CeremonyExists || CeremonyChanged || NewCategoryCount + NewMovieCount + ImdbIdsAdded + NominationsToAdd + WinnersToUpdate + NomineesToFill > 0;
		public bool CeremonyChanged => CeremonyExists && (Date?.Date != ExistingDate?.Date || (Host ?? "") != (ExistingHost ?? ""));
	}

	/// <summary>Compares a ceremony read from Wikipedia with the database and works out what to add or change.</summary>
	public static class ImportPlanner
	{
		/// <summary>
		/// Wikipedia article of each category → the name it has in this database. Used when the names differ,
		/// and for old names: "Outstanding Production" (10th) links to the Best Picture article too.
		/// </summary>
		static readonly Dictionary<string, string> CategoryNameByArticle = new(StringComparer.OrdinalIgnoreCase)
		{
			["Academy Award for Best Picture"] = "Best Picture",
			["Academy Award for Best Director"] = "Best Directing",
			["Academy Award for Best Actor"] = "Best Actor",
			["Academy Award for Best Actress"] = "Best Actress",
			["Academy Award for Best Supporting Actor"] = "Best Actor in a Supporting Role",
			["Academy Award for Best Supporting Actress"] = "Best Actress in a Supporting Role",
			["Academy Award for Best Original Screenplay"] = "Best Writing (Original Screenplay)",
			["Academy Award for Best Adapted Screenplay"] = "Best Writing (Adapted Screenplay)",
			["Academy Award for Best Animated Feature"] = "Best Animated Feature Film",
			["Academy Award for Best International Feature Film"] = "Best International Feature Film",
			["Academy Award for Best Documentary Feature Film"] = "Best Documentary Feature Film",
			["Academy Award for Best Documentary Short Film"] = "Best Documentary Short Film",
			["Academy Award for Best Animated Short Film"] = "Best Animated Short Film",
			["Academy Award for Best Live Action Short Film"] = "Best Live Action Short Film",
			["Academy Award for Achievement in Casting"] = "Best Casting",
			["Academy Award for Best Cinematography"] = "Best Cinematography",
			["Academy Award for Best Costume Design"] = "Best Costume Design",
			["Academy Award for Best Film Editing"] = "Best Film Editing",
			["Academy Award for Best Makeup and Hairstyling"] = "Best Makeup and Hairstyling",
			["Academy Award for Best Production Design"] = "Best Production Design",
			["Academy Award for Best Original Score"] = "Best Music (Original Score)",
			["Academy Award for Best Original Song"] = "Best Music (Original Song)",
			["Academy Award for Best Sound"] = "Best Sound",
			["Academy Award for Best Visual Effects"] = "Best Visual Effects",
		};

		public static ImportPlan Build(ScrapedCeremony scraped, ImportContext db)
		{
			var plan = new ImportPlan
			{
				CeremonyId = scraped.Number,
				CeremonyExists = db.CeremonyExists,
				Date = scraped.Date ?? db.CeremonyDate,
				Host = scraped.Host ?? db.CeremonyHost,
				ExistingDate = db.CeremonyDate,
				ExistingHost = db.CeremonyHost,
			};
			plan.Warnings.AddRange(scraped.Warnings);

			// Some ceremonies have several categories linking to the same article (black-and-white and
			// colour cinematography, the old short film categories...). Those can't be told apart by the
			// article, so they're matched on their names instead.
			var articleCounts = scraped.Categories.Where(c => c.Article != null)
				.GroupBy(c => c.Article!, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

			int nextSortIndex = (db.Categories.Max(c => c.SortIndex) ?? 0) + 10;
			var moviesByTitle = new Dictionary<string, PlannedMovie>();
			var unmatchedExisting = new List<ExistingNomination>(db.Nominations);

			foreach (ScrapedCategory sc in scraped.Categories)
			{
				var category = new PlannedCategory { Name = sc.Name };
				ExistingCategory? existing = null;
				if (sc.Article != null && articleCounts[sc.Article] == 1 && CategoryNameByArticle.TryGetValue(sc.Article, out string? ourName))
					existing = db.Categories.FirstOrDefault(c => SameText(c.Name, ourName));
				existing ??= db.Categories.FirstOrDefault(c => SameText(c.Name, sc.Name));
				// The same new category twice in one page (shouldn't happen, but just in case): merge them.
				PlannedCategory? sameNew = existing == null ? plan.Categories.FirstOrDefault(c => c.ExistingId == null && SameText(c.Name, sc.Name)) : null;
				if (sameNew != null)
					category = sameNew;
				else if (existing != null)
				{
					category.ExistingId = existing.Id;
					category.Name = existing.Name;
					category.SortIndex = existing.SortIndex ?? 0;
				}
				else
				{
					category.SortIndex = nextSortIndex;
					nextSortIndex += 10;
				}

				foreach (ScrapedNomination sn in sc.Nominations)
				{
					PlannedMovie movie = FindOrAddMovie(sn, scraped, db, plan, moviesByTitle);
					var nomination = new PlannedNomination { Movie = movie, Nominee = sn.Nominee, Winner = sn.Winner, Action = NominationAction.Add };

					if (category.ExistingId != null && movie.ExistingId != null)
					{
						ExistingNomination? match = FindExisting(unmatchedExisting, category.ExistingId.Value, movie.ExistingId.Value, sn.Nominee);
						if (match != null)
						{
							unmatchedExisting.Remove(match);
							nomination.ExistingId = match.Id;
							// Saved nominee text is never changed, except that an empty one is filled in.
							bool savedEmpty = string.IsNullOrWhiteSpace(match.Nominee);
							nomination.FillNominee = savedEmpty && !string.IsNullOrWhiteSpace(sn.Nominee);
							nomination.ExistingNominee = savedEmpty || SameText(match.Nominee!, sn.Nominee ?? "") ? null : match.Nominee;
							// Only touch winners once Wikipedia has winners for the category,
							// so importing before ceremony night doesn't clear anything.
							bool winner = sc.HasWinner ? sn.Winner : match.Winner;
							nomination.Winner = winner;
							nomination.Action = winner != match.Winner ? NominationAction.UpdateWinner : NominationAction.Unchanged;
						}
					}
					category.Nominations.Add(nomination);
				}
				if (sameNew == null)
					plan.Categories.Add(category);
			}

			foreach (ExistingNomination left in unmatchedExisting)
			{
				string categoryName = db.Categories.FirstOrDefault(c => c.Id == left.CategoryId)?.Name ?? $"category {left.CategoryId}";
				string title = db.Movies.FirstOrDefault(m => m.Id == left.MovieId)?.Title ?? $"movie {left.MovieId}";
				plan.NotOnWikipedia.Add($"{categoryName}: {title}{(string.IsNullOrEmpty(left.Nominee) ? "" : " – " + left.Nominee)}");
			}
			return plan;
		}

		/// <summary>
		/// A film is usually nominated in several categories, and the same title can belong to different films
		/// (Frankenstein 1931 and 2025). So a film in the database is only reused when its IMDb ID matches, or its
		/// title matches and it hasn't got a different IMDb ID and it's nominated in this ceremony or the one before
		/// or after (or nowhere). Otherwise a new movie is added.
		/// </summary>
		static PlannedMovie FindOrAddMovie(ScrapedNomination sn, ScrapedCeremony scraped, ImportContext db, ImportPlan plan, Dictionary<string, PlannedMovie> moviesByTitle)
		{
			string key = Normalize(sn.FilmTitle);
			if (moviesByTitle.TryGetValue(key, out PlannedMovie? known))
			{
				if (known.ImdbId == null && sn.ImdbId != null)
				{
					known.ImdbId = sn.ImdbId;
					known.AddImdbId = known.ExistingId != null;
				}
				return known;
			}

			// The film may be linked (and so have an IMDb ID) in another line on the page than this one.
			string? imdb = sn.ImdbId ?? scraped.Categories.SelectMany(c => c.Nominations)
				.FirstOrDefault(n => n.ImdbId != null && Normalize(n.FilmTitle) == key)?.ImdbId;

			ExistingMovie? existing = imdb == null ? null : db.Movies.FirstOrDefault(m => m.ImdbId == imdb);
			if (existing == null)
			{
				var sameTitle = db.Movies.Where(m => Normalize(m.Title) == key && (m.ImdbId == null || imdb == null || m.ImdbId == imdb)).ToList();
				existing = sameTitle.FirstOrDefault(m => NominatedNear(db, m.Id, scraped.Number));
				if (existing == null && sameTitle.Count > 0)
					plan.Warnings.Add($"\"{sn.FilmTitle}\" is already in the database, but nominated in other years, so it's added as a different film.");
			}

			var movie = new PlannedMovie
			{
				ExistingId = existing?.Id,
				Title = existing?.Title ?? sn.FilmTitle,
				ImdbId = existing?.ImdbId ?? imdb,
				AddImdbId = existing != null && existing.ImdbId == null && imdb != null
			};
			moviesByTitle[key] = movie;
			plan.Movies.Add(movie);
			return movie;
		}

		static bool NominatedNear(ImportContext db, int movieId, int ceremony)
		{
			if (!db.MovieCeremonies.TryGetValue(movieId, out HashSet<int>? ceremonies) || ceremonies.Count == 0)
				return true;
			return ceremonies.Any(c => Math.Abs(c - ceremony) <= 1);
		}

		/// <summary>Finds the saved nomination for the same category and movie. When a movie has several
		/// (two supporting actresses from the same film), the nominee's name decides.</summary>
		static ExistingNomination? FindExisting(List<ExistingNomination> candidates, int categoryId, int movieId, string? nominee)
		{
			var same = candidates.Where(n => n.CategoryId == categoryId && n.MovieId == movieId).ToList();
			if (same.Count <= 1)
				return same.FirstOrDefault();
			return same.FirstOrDefault(n => SameText(n.Nominee ?? "", nominee ?? ""))
				?? same.OrderByDescending(n => CommonWords(n.Nominee, nominee)).First();
		}

		static int CommonWords(string? a, string? b)
		{
			var wordsA = Normalize(a ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
			return Normalize(b ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Count(wordsA.Contains);
		}

		static bool SameText(string a, string b) => Normalize(a) == Normalize(b);

		/// <summary>Lower case, accents kept, punctuation and extra spaces ignored.</summary>
		public static string Normalize(string s)
		{
			var sb = new StringBuilder();
			foreach (char c in s.Normalize(NormalizationForm.FormC).ToLowerInvariant())
			{
				if (char.IsLetterOrDigit(c))
					sb.Append(c);
				else if (sb.Length > 0 && sb[^1] != ' ')
					sb.Append(' ');
			}
			return sb.ToString().Trim();
		}
	}
}
