using MySql.Data;
using MySql.Data.MySqlClient;
using System.Data;


namespace Oscars.Data
{
	public class Database
	{

		private readonly string MySQLConnectionString;

		public Database(IConfiguration configuration)
		{
			// Never put the connection string in the source code (the repo is public).
			// Locally: user secrets ("Manage User Secrets" in Visual Studio), key ConnectionStrings:Oscars.
			// Docker: environment variable ConnectionStrings__Oscars.
			MySQLConnectionString = configuration.GetConnectionString("Oscars")
				?? throw new InvalidOperationException("The connection string 'Oscars' is not configured. Set ConnectionStrings:Oscars in user secrets, or the environment variable ConnectionStrings__Oscars.");
		}

		public async Task<DataTable> GetCeremonies()
		{
			DataTable dt = new DataTable();

			using (MySqlConnection conn = new MySqlConnection(MySQLConnectionString))
			{
				// Connect to the database
				conn.Open();
				// The MySqlCommand class represents a SQL statement to execute against a MySQL database
				// Read rows - Limit for testing purpose to 15 records
				MySqlCommand selectCommand = new MySqlCommand("SELECT * FROM Ceremonies ORDER BY ID DESC", conn);
				// execute the reader To query the database. Results are usually returned in a MySqlDataReader object, created by ExecuteReader.
				using (var rdr = await selectCommand.ExecuteReaderAsync())
				{
					dt.Load(rdr);
				}
				conn.Close();
			}
			return dt;
		}

		public async Task<DataTable> GetNominations(int ceremonyId)
		{
			DataTable dt = new DataTable();

			using (MySqlConnection conn = new MySqlConnection(MySQLConnectionString))
			{
				// Connect to the database
				conn.Open();
				// The MySqlCommand class represents a SQL statement to execute against a MySQL database
				// Read rows - Limit for testing purpose to 15 records
				MySqlCommand selectCommand = new MySqlCommand("SELECT * FROM Nominations WHERE CeremonyId = " + ceremonyId, conn);
				// execute the reader To query the database. Results are usually returned in a MySqlDataReader object, created by ExecuteReader.
				using (var rdr = await selectCommand.ExecuteReaderAsync())
				{
					dt.Load(rdr);
				}
				conn.Close();
			}
			return dt;
		}

		public async Task<DataTable> GetUsersParticipating(int ceremonyId)
		{
			DataTable dt = new DataTable();

			using (MySqlConnection conn = new MySqlConnection(MySQLConnectionString))
			{
				// Connect to the database
				conn.Open();
				// The MySqlCommand class represents a SQL statement to execute against a MySQL database
				// Read rows - Limit for testing purpose to 15 records
				MySqlCommand selectCommand = new MySqlCommand("SELECT Users.ID,Users.Name,Users.ShortName,Ceremonies.ID AS CeremonyID FROM Users INNER JOIN UserParticipatingThisYear ON UserID=Users.ID INNER JOIN Ceremonies ON CeremonyID=Ceremonies.ID WHERE Ceremonies.ID=" + ceremonyId, conn);
				// execute the reader To query the database. Results are usually returned in a MySqlDataReader object, created by ExecuteReader.
				using (var rdr = await selectCommand.ExecuteReaderAsync())
				{
					dt.Load(rdr);
				}
				conn.Close();
			}
			return dt;
		}

		public async Task<DataTable> GetCategories(int ceremonyId)
		{
			DataTable dt = new DataTable();

			using (MySqlConnection conn = new MySqlConnection(MySQLConnectionString))
			{
				// Connect to the database
				conn.Open();
				// The MySqlCommand class represents a SQL statement to execute against a MySQL database
				// Read rows - Limit for testing purpose to 15 records
				MySqlCommand selectCommand = new MySqlCommand($"SELECT Categories.ID, Categories.Name, Categories.NomineeLabel FROM Nominations INNER JOIN Ceremonies ON Ceremonies.ID=CeremonyID AND CeremonyID={ceremonyId} INNER JOIN Categories ON CategoryID=Categories.ID GROUP BY CategoryID ORDER BY SortIndex", conn);
				// execute the reader To query the database. Results are usually returned in a MySqlDataReader object, created by ExecuteReader.
				using (var rdr = await selectCommand.ExecuteReaderAsync())
				{
					dt.Load(rdr);
				}
				conn.Close();
			}
			return dt;
		}

		public async Task<DataTable> GetNominations(int ceremonyId, int categoryId)
		{
			DataTable dt = new DataTable();

			using (MySqlConnection conn = new MySqlConnection(MySQLConnectionString))
			{
				// Connect to the database
				conn.Open();
				// The MySqlCommand class represents a SQL statement to execute against a MySQL database
				// Read rows - Limit for testing purpose to 15 records
				MySqlCommand selectCommand = new MySqlCommand($"SELECT Movies.*, Nominations.Nominee, Nominations.Winner, Nominations.ID as NomId FROM Nominations INNER JOIN Ceremonies ON CeremonyID=Ceremonies.ID AND Ceremonies.ID={ceremonyId} INNER JOIN Movies ON MovieID = Movies.ID WHERE CategoryID = {categoryId};", conn);
				// execute the reader To query the database. Results are usually returned in a MySqlDataReader object, created by ExecuteReader.
				using (var rdr = await selectCommand.ExecuteReaderAsync())
				{
					dt.Load(rdr);
				}
				conn.Close();
			}
			return dt;
		}

		public async Task<DataTable> GetUsersSeen(int movieId)
		{
			DataTable dt = new DataTable();

			using (MySqlConnection conn = new MySqlConnection(MySQLConnectionString))
			{
				// Connect to the database
				conn.Open();
				// The MySqlCommand class represents a SQL statement to execute against a MySQL database
				// Read rows - Limit for testing purpose to 15 records
				MySqlCommand selectCommand = new MySqlCommand($"SELECT ID,Name FROM Users INNER JOIN MovieSeen ON UserID=Users.ID AND MovieID={movieId}", conn);
				// execute the reader To query the database. Results are usually returned in a MySqlDataReader object, created by ExecuteReader.
				using (var rdr = await selectCommand.ExecuteReaderAsync())
				{
					dt.Load(rdr);
				}
				conn.Close();
			}
			return dt;
		}

		public async Task<DataTable> GetUsersWant(int nomId)
		{
			DataTable dt = new DataTable();

			using (MySqlConnection conn = new MySqlConnection(MySQLConnectionString))
			{
				// Connect to the database
				conn.Open();
				// The MySqlCommand class represents a SQL statement to execute against a MySQL database
				// Read rows - Limit for testing purpose to 15 records
				MySqlCommand selectCommand = new MySqlCommand($"SELECT ID,Name FROM Users INNER JOIN UserWantsToWin ON UserID=Users.ID AND NominationID={nomId}", conn);
				// execute the reader To query the database. Results are usually returned in a MySqlDataReader object, created by ExecuteReader.
				using (var rdr = await selectCommand.ExecuteReaderAsync())
				{
					dt.Load(rdr);
				}
				conn.Close();
			}
			return dt;
		}

		public async Task<DataTable> GetUsersThink(int nomId)
		{
			DataTable dt = new DataTable();

			using (MySqlConnection conn = new MySqlConnection(MySQLConnectionString))
			{
				// Connect to the database
				conn.Open();
				// The MySqlCommand class represents a SQL statement to execute against a MySQL database
				// Read rows - Limit for testing purpose to 15 records
				MySqlCommand selectCommand = new MySqlCommand($"SELECT ID,Name FROM Users INNER JOIN UserThinksWillWin ON UserID=Users.ID AND NominationID={nomId}", conn);
				// execute the reader To query the database. Results are usually returned in a MySqlDataReader object, created by ExecuteReader.
				using (var rdr = await selectCommand.ExecuteReaderAsync())
				{
					dt.Load(rdr);
				}
				conn.Close();
			}
			return dt;
		}

		public async Task<DataTable> GetMovieWins(int movieId, int ceremonyId)
		{
			DataTable dt = new DataTable();
			using (MySqlConnection conn = new MySqlConnection(MySQLConnectionString))
			{
				// Connect to the database
				conn.Open();
				// The MySqlCommand class represents a SQL statement to execute against a MySQL database
				// Read rows - Limit for testing purpose to 15 records
				MySqlCommand selectCommand = new MySqlCommand($"SELECT Winner, Categories.Name FROM Nominations INNER JOIN Categories ON Categories.ID = Nominations.CategoryID WHERE MovieID={movieId} AND CeremonyID={ceremonyId};", conn);
				// execute the reader To query the database. Results are usually returned in a MySqlDataReader object, created by ExecuteReader.
				using (var rdr = await selectCommand.ExecuteReaderAsync())
				{
					dt.Load(rdr);
				}
				conn.Close();
			}
			return dt;
		}

		public async Task<DataTable> GetNumberOfNominations(int ceremonyId)
		{
			DataTable dt = new DataTable();

			using (MySqlConnection conn = new MySqlConnection(MySQLConnectionString))
			{
				// Connect to the database
				conn.Open();
				// The MySqlCommand class represents a SQL statement to execute against a MySQL database
				// Read rows - Limit for testing purpose to 15 records
				MySqlCommand selectCommand = new MySqlCommand($"SELECT Count(MovieId) AS NumNominations, COALESCE(SuM(Winner),0) AS Wins, WatchTogether, MovieId, Title, URL, ImdbId FROM Nominations INNER JOIN Movies ON Movies.ID=Nominations.MovieId WHERE CeremonyId={ceremonyId} GROUP BY MovieId ORDER BY NumNominations DESC, MovieId;", conn);
				// execute the reader To query the database. Results are usually returned in a MySqlDataReader object, created by ExecuteReader.
				using (var rdr = await selectCommand.ExecuteReaderAsync())
				{
					dt.Load(rdr);
				}
				conn.Close();
			}
			return dt;
		}

		// All writes use query parameters, so text such as "Can't find it" is saved correctly
		// and can't be used for SQL injection.
		private async Task ExecuteAsync(string sql, params (string Name, object? Value)[] parameters)
		{
			using (MySqlConnection conn = new MySqlConnection(MySQLConnectionString))
			{
				await conn.OpenAsync();
				using (MySqlCommand cmd = new MySqlCommand(sql, conn))
				{
					foreach (var (name, value) in parameters)
						cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
					await cmd.ExecuteNonQueryAsync();
				}
			}
		}

		public Task SetTogether(int movieId, bool together)
		{
			return ExecuteAsync("UPDATE Movies SET WatchTogether=@together WHERE ID=@movieId",
				("@together", together ? 1 : 0), ("@movieId", movieId));
		}

		// INSERT IGNORE: if someone else ticked the same box a moment earlier, the row already exists and that's fine.
		public Task SetMovieSeenByUser(int movieId, int userId, bool seen)
		{
			string sql = seen
				? "INSERT IGNORE INTO MovieSeen (MovieID, UserID) VALUES (@movieId, @userId)"
				: "DELETE FROM MovieSeen WHERE MovieID=@movieId AND UserID=@userId";
			return ExecuteAsync(sql, ("@movieId", movieId), ("@userId", userId));
		}

		public Task SetUserWants(int nomId, int userId, bool wants)
		{
			string sql = wants
				? "INSERT IGNORE INTO UserWantsToWin (NominationID, UserID) VALUES (@nomId, @userId)"
				: "DELETE FROM UserWantsToWin WHERE NominationID=@nomId AND UserID=@userId";
			return ExecuteAsync(sql, ("@nomId", nomId), ("@userId", userId));
		}

		public Task SetUserThinks(int nomId, int userId, bool thinks)
		{
			string sql = thinks
				? "INSERT IGNORE INTO UserThinksWillWin (NominationID, UserID) VALUES (@nomId, @userId)"
				: "DELETE FROM UserThinksWillWin WHERE NominationID=@nomId AND UserID=@userId";
			return ExecuteAsync(sql, ("@nomId", nomId), ("@userId", userId));
		}

		public Task SetAvailable(int movieId, string text)
		{
			return ExecuteAsync("UPDATE Movies SET URL=@url WHERE ID=@movieId",
				("@url", text), ("@movieId", movieId));
		}

		// The ID is the ceremony number (e.g. 98 for the 98th Academy Awards), so it's set here, not generated.
		// Fails with a duplicate key error if that ceremony already exists.
		public Task AddCeremony(int id, DateTime date, string? host)
		{
			return ExecuteAsync("INSERT INTO Ceremonies (ID, Date, Host) VALUES (@id, @date, @host)",
				("@id", id), ("@date", date.Date), ("@host", string.IsNullOrWhiteSpace(host) ? null : host.Trim()));
		}

		// ---------------------------------------------------------------- Movie page

		private async Task<DataTable> QueryAsync(string sql, params (string Name, object? Value)[] parameters)
		{
			DataTable dt = new DataTable();
			using (MySqlConnection conn = new MySqlConnection(MySQLConnectionString))
			{
				await conn.OpenAsync();
				using (MySqlCommand cmd = new MySqlCommand(sql, conn))
				{
					foreach (var (name, value) in parameters)
						cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
					using (var rdr = await cmd.ExecuteReaderAsync())
						dt.Load(rdr);
				}
			}
			return dt;
		}

		public Task<DataTable> GetMovie(int movieId)
		{
			return QueryAsync("SELECT * FROM Movies WHERE ID=@id", ("@id", movieId));
		}

		/// <summary>All of a movie's nominations, in every ceremony: latest ceremony first, categories in their usual order.</summary>
		public Task<DataTable> GetMovieNominations(int movieId)
		{
			return QueryAsync(
				"SELECT Nominations.ID AS NomId, Nominations.CeremonyID, Ceremonies.Date AS CeremonyDate, Categories.Name AS Category, Nominations.Nominee, Nominations.Winner "
				+ "FROM Nominations INNER JOIN Categories ON Categories.ID = Nominations.CategoryID INNER JOIN Ceremonies ON Ceremonies.ID = Nominations.CeremonyID "
				+ "WHERE Nominations.MovieID=@id ORDER BY Nominations.CeremonyID DESC, Categories.SortIndex",
				("@id", movieId));
		}

		// ---------------------------------------------------------------- Import from Wikipedia

		/// <summary>Reads what ImportPlanner needs to compare a ceremony from Wikipedia with the database.</summary>
		public async Task<ImportContext> GetImportContext(int ceremonyId)
		{
			var context = new ImportContext();
			using (MySqlConnection conn = new MySqlConnection(MySQLConnectionString))
			{
				await conn.OpenAsync();

				using (var cmd = new MySqlCommand("SELECT Date, Host FROM Ceremonies WHERE ID=@id", conn))
				{
					cmd.Parameters.AddWithValue("@id", ceremonyId);
					using (var rdr = await cmd.ExecuteReaderAsync())
						if (await rdr.ReadAsync())
						{
							context.CeremonyExists = true;
							context.CeremonyDate = rdr.IsDBNull(0) ? null : rdr.GetDateTime(0);
							context.CeremonyHost = rdr.IsDBNull(1) ? null : rdr.GetString(1);
						}
				}

				using (var cmd = new MySqlCommand("SELECT ID, Name, SortIndex FROM Categories", conn))
				using (var rdr = await cmd.ExecuteReaderAsync())
					while (await rdr.ReadAsync())
						context.Categories.Add(new ExistingCategory(rdr.GetInt32(0), rdr.GetString(1), rdr.IsDBNull(2) ? null : rdr.GetInt32(2)));

				using (var cmd = new MySqlCommand("SELECT ID, Title, ImdbId FROM Movies", conn))
				using (var rdr = await cmd.ExecuteReaderAsync())
					while (await rdr.ReadAsync())
						context.Movies.Add(new ExistingMovie(rdr.GetInt32(0), rdr.GetString(1), rdr.IsDBNull(2) || string.IsNullOrWhiteSpace(rdr.GetString(2)) ? null : rdr.GetString(2).Trim()));

				using (var cmd = new MySqlCommand("SELECT DISTINCT MovieID, CeremonyID FROM Nominations", conn))
				using (var rdr = await cmd.ExecuteReaderAsync())
					while (await rdr.ReadAsync())
					{
						int movieId = rdr.GetInt32(0);
						if (!context.MovieCeremonies.TryGetValue(movieId, out HashSet<int>? ceremonies))
							context.MovieCeremonies[movieId] = ceremonies = new HashSet<int>();
						ceremonies.Add(rdr.GetInt32(1));
					}

				using (var cmd = new MySqlCommand("SELECT ID, MovieID, CategoryID, Nominee, Winner FROM Nominations WHERE CeremonyID=@id", conn))
				{
					cmd.Parameters.AddWithValue("@id", ceremonyId);
					using (var rdr = await cmd.ExecuteReaderAsync())
						while (await rdr.ReadAsync())
							context.Nominations.Add(new ExistingNomination(rdr.GetInt32(0), rdr.GetInt32(1), rdr.GetInt32(2),
								rdr.IsDBNull(3) ? null : rdr.GetString(3), !rdr.IsDBNull(4) && Convert.ToInt32(rdr.GetValue(4)) == 1));
				}
			}
			return context;
		}

		/// <summary>
		/// Saves an import: the ceremony, new categories and movies, IMDb IDs, new nominations and changed winners.
		/// Everything is saved in one transaction, so if anything fails nothing is saved.
		/// Winner is saved as 1 for winners and NULL for everyone else, like the hand-entered data.
		/// </summary>
		public async Task ApplyImport(ImportPlan plan)
		{
			if (plan.Date == null)
				throw new InvalidOperationException("The ceremony needs a date.");

			using (MySqlConnection conn = new MySqlConnection(MySQLConnectionString))
			{
				await conn.OpenAsync();
				using (MySqlTransaction transaction = await conn.BeginTransactionAsync())
				{
					async Task<long> Run(string sql, params (string Name, object? Value)[] parameters)
					{
						using (var cmd = new MySqlCommand(sql, conn, transaction))
						{
							foreach (var (name, value) in parameters)
								cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
							await cmd.ExecuteNonQueryAsync();
							return cmd.LastInsertedId;
						}
					}

					string? host = string.IsNullOrWhiteSpace(plan.Host) ? null : plan.Host.Trim();
					if (plan.CeremonyExists)
						await Run("UPDATE Ceremonies SET Date=@date, Host=@host WHERE ID=@id",
							("@id", plan.CeremonyId), ("@date", plan.Date.Value.Date), ("@host", host));
					else
						await Run("INSERT INTO Ceremonies (ID, Date, Host) VALUES (@id, @date, @host)",
							("@id", plan.CeremonyId), ("@date", plan.Date.Value.Date), ("@host", host));

					foreach (PlannedCategory category in plan.Categories.Where(c => c.ExistingId == null))
						category.NewId = (int)await Run("INSERT INTO Categories (Name, SortIndex) VALUES (@name, @sort)",
							("@name", category.Name), ("@sort", category.SortIndex));

					foreach (PlannedMovie movie in plan.Movies)
					{
						if (movie.ExistingId == null)
							movie.NewId = (int)await Run("INSERT INTO Movies (Title, ImdbId) VALUES (@title, @imdb)",
								("@title", movie.Title), ("@imdb", movie.ImdbId));
						else if (movie.AddImdbId)
							await Run("UPDATE Movies SET ImdbId=@imdb WHERE ID=@id AND (ImdbId IS NULL OR TRIM(ImdbId) = '')",
								("@imdb", movie.ImdbId), ("@id", movie.ExistingId.Value));
					}

					foreach (PlannedCategory category in plan.Categories)
						foreach (PlannedNomination nomination in category.Nominations)
						{
							object? winner = nomination.Winner ? 1 : null;
							if (nomination.Action == NominationAction.Add)
								await Run("INSERT INTO Nominations (MovieID, CategoryID, CeremonyID, Nominee, Winner) VALUES (@movie, @category, @ceremony, @nominee, @winner)",
									("@movie", nomination.Movie.Id), ("@category", category.Id), ("@ceremony", plan.CeremonyId),
									("@nominee", nomination.Nominee), ("@winner", winner));
							else if (nomination.Action == NominationAction.UpdateWinner)
								await Run("UPDATE Nominations SET Winner=@winner WHERE ID=@id",
									("@winner", winner), ("@id", nomination.ExistingId!.Value));
							// Only an empty saved nominee is filled in; text someone typed is left alone.
							if (nomination.FillNominee && nomination.ExistingId != null)
								await Run("UPDATE Nominations SET Nominee=@nominee WHERE ID=@id AND (Nominee IS NULL OR TRIM(Nominee) = '')",
									("@nominee", nomination.Nominee), ("@id", nomination.ExistingId.Value));
						}

					await transaction.CommitAsync();
				}
			}
		}
	}
}