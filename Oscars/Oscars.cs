using Oscars.Components.Pages;
using Oscars.Data;
using System.Data;

namespace Oscars
{
	public class Oscars
	{
		public static string ordinalSuffix(int num)
		{
			var ones = num % 10;
			var tens = Math.Floor(num / 10.0) % 10;
			if (tens == 1)
				return "th";
			else
				return ones switch
				{
					1 => "st",
					2 => "nd",
					3 => "rd",
					_ => "th"
				};
		}

		// Returns the year of a ceremony's Date value, or "" if it can't be read.
		public static string ceremonyYear(object? date)
		{
			return date switch
			{
				DateTime d => d.Year.ToString(),
				MySql.Data.Types.MySqlDateTime m when m.IsValidDateTime => m.Year.ToString(),
				_ => DateTime.TryParse(date?.ToString(), out var parsed) ? parsed.Year.ToString() : ""
			};
		}

	}
}
