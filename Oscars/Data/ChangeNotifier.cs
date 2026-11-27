using System.Data;

namespace Oscars.Data
{
	public enum ChangeKind { MovieSeen, MovieTogether, MovieAvailable, UserWants, UserThinks }

	/// <summary>
	/// Describes one saved change. Id is a movie ID or a nomination ID depending on Kind.
	/// Value is the new value for MovieTogether (bool) and MovieAvailable (string).
	/// Sender is the component that made the change, so it can ignore its own notifications.
	/// </summary>
	public record DataChange(ChangeKind Kind, int Id, object? Value, object? Sender);

	/// <summary>
	/// Registered as a singleton: every open page (one per browser) subscribes, and a page
	/// that saves a change announces it so the other pages can update themselves.
	/// Works as long as the site runs as a single server instance.
	/// </summary>
	public class ChangeNotifier
	{
		public event Func<DataChange, Task>? Changed;

		public void Notify(DataChange change)
		{
			var handlers = Changed;
			if (handlers == null)
				return;
			// Run each subscriber on its own, so a slow or broken page doesn't hold up the one that saved.
			foreach (Func<DataChange, Task> handler in handlers.GetInvocationList())
				_ = RunHandler(handler, change);
		}

		private static async Task RunHandler(Func<DataChange, Task> handler, DataChange change)
		{
			try
			{
				await handler(change);
			}
			catch (Exception ex)
			{
				Console.Error.WriteLine($"ChangeNotifier: a subscriber failed to handle {change.Kind} {change.Id}: {ex.Message}");
			}
		}
	}

	public static class DataTableExtensions
	{
		/// <summary>Sets a column on every row whose idColumn equals id (used to apply Together/Available changes).</summary>
		public static void SetMovieValue(this DataTable table, string idColumn, int id, string column, object? value)
		{
			if (!table.Columns.Contains(column) || !table.Columns.Contains(idColumn))
				return;
			DataColumn col = table.Columns[column]!;
			col.ReadOnly = false;
			object newValue = value switch
			{
				null => DBNull.Value,
				bool b when col.DataType != typeof(bool) => Convert.ChangeType(b ? 1 : 0, col.DataType),
				_ => value
			};
			foreach (DataRow row in table.Rows)
				if (row[idColumn] is int rowId && rowId == id)
					row[column] = newValue;
		}
	}
}
