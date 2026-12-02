using System;

namespace Server.Items
{
	/// <summary>
	/// Shared name repair for the female leather and studded bustier pieces.
	/// The art labels these pieces "... Bustier Arms" (tiledata) or
	/// "Leather Bustier Arms" (the old type-derived label used by the gift and
	/// level artefact books), so every incarnation carried a different name.
	/// New copies are built with the short name and saved copies are moved over
	/// the first time they load, which keeps the plain, gift and level pieces
	/// reading the same.
	/// </summary>
	public static class ArmorNaming
	{
		public const string LeatherBustier = "Leather Bustier";
		public const string StuddedBustier = "Studded Bustier";

		/// <summary>
		/// Returns the short bustier name for a copy that still carries a retired
		/// label, and leaves anything else untouched - a player's own title, a
		/// loot-generated or legend title. Titles that merely contain the old
		/// "Bustier Arms" wording (e.g. "Bob's Unusual Leather Bustier Arms") are
		/// shortened in place so their adjectives survive.
		/// </summary>
		public static string ShortenBustier( string name, bool studded )
		{
			string shortened = studded ? StuddedBustier : LeatherBustier;

			if ( name == null || name == "" )
				return shortened;

			if ( Insensitive.Equals( name, shortened ) )
				return shortened;

			if ( Insensitive.Equals( name, studded ? "studded bustier" : "leather bustier" ) )
				return shortened;

			if ( name.IndexOf( "Bustier Arms", StringComparison.Ordinal ) >= 0 )
				return name.Replace( "Bustier Arms", "Bustier" );

			return name;
		}
	}
}
