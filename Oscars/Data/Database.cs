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
				MySqlCommand selectCommand = new MySqlCommand($"SELECT Categories.ID, Categories.Name FROM Nominations INNER JOIN Ceremonies ON Ceremonies.ID=CeremonyID AND CeremonyID={ceremonyId} INNER JOIN Categories ON CategoryID=Categories.ID GROUP BY CategoryID ORDER BY SortIndex", conn);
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
				MySqlCommand selectCommand = new MySqlCommand($"SELECT Count(MovieId) AS NumNominations, COALESCE(SuM(Winner),0) AS Wins, WatchTogether, MovieId, Title, URL FROM Nominations INNER JOIN Movies ON Movies.ID=Nominations.MovieId WHERE CeremonyId={ceremonyId} GROUP BY MovieId ORDER BY NumNominations DESC, MovieId;", conn);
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
	}
}