using System;
using System.Collections.Generic;
using Server.Items;
using Server.Mobiles;

namespace Server
{
	// Diablo-style rarity tiers. Artefacts are the top tier and keep their own
	// marker in addition to the tier line.
	public enum LootTier
	{
		None = 0,
		Common,
		Magic,
		Rare,
		Legendary,
		Ancient,
		Primal,
		Artefact
	}

	// Hand-authored uniques — quest rewards, assembled relics and the like — are
	// not rolled loot, so they stay outside the tier system entirely: no tier
	// line, no combined rank line, no tier name tint and no tier label hue.
	// Script item classes opt out by implementing this marker (the same way
	// IRelic marks relics), which keeps the decision with the item itself.
	public interface ILootTierExempt
	{
	}

	// Ranks equipment by a power estimate and adds a coloured tier line where the
	// artefact marker would appear (Item.AddNameProperties calls ItemRank.AppendTier
	// at that exact spot). Artefacts are always the top tier.
	//
	// Power = the shard's own weighted property budget, i.e. the same weights
	// ItemInformation.AddUpBenefits uses when pricing loot for vendors, with the
	// item's base price removed. A small material and quality adjustment is added
	// on top. Because the budget only counts what the item actually rolled, it is
	// a direct estimate of how much power the item carries.
	public static class ItemRank
	{
		private static readonly string[] m_Names = { "", "Common", "Magic", "Rare", "Legendary", "Ancient", "Primal", "Artefact" };
		private static readonly string[] m_Hues = { "", "C7C7C7", "6C8CFF", "FFFF99", "FF9C40", "FF5A5A", "D46AFF", "FFC000" };

		// Cumulative power floors; index matches LootTier. Power is the shard's own
		// weighted property budget (AddUpBenefits). Ancient/Primal stay at 500/700;
		// Magic deliberately covers a wide band (80-219), Rare starts at 220 and
		// Legendary at 400 so the name only applies to genuinely strong rolls.
		private static readonly int[] m_PowerFloor = { 0, 0, 80, 220, 400, 500, 700 };

		[ThreadStatic]
		private static Mobile m_Viewer;

		// Per-tooltip memo for GetTier. The power estimate walks every property of
		// the item, and one tooltip build asks for the tier from up to four places
		// (header hue, coloured name, tier line, rank summary), so the answer is
		// computed once per item per build. Cleared with the display session; calls
		// made outside a session always compute.
		[ThreadStatic]
		private static Dictionary<Item, LootTier> m_TierCache;

		// The per-player OPL build sets the viewer, so the tier line and name tint
		// follow that player's preference. Cached shared property lists are built
		// with no viewer and stay neutral (normal name, no tier line).
		public static void BeginDisplay( Mobile viewer )
		{
			m_Viewer = viewer;
			m_TierCache = null;
		}

		public static void EndDisplay()
		{
			m_Viewer = null;
			m_TierCache = null;
		}

		public static bool IsDisplayEnabled( Mobile m )
		{
			PlayerMobile pm = m as PlayerMobile;

			return pm == null || pm.Preferences.ShowLootTiers;
		}

		private static bool IsDisplayVisible()
		{
			return m_Viewer != null && IsDisplayEnabled( m_Viewer );
		}

		public static void AppendTier( Item item, ObjectPropertyList list )
		{
			if ( !IsDisplayVisible() )
				return;

			// Artefacts already carry their own marker line; their tier only drives
			// the name/label colour, so do not print a second "Artefact" line.
			if ( IsArtefact( item ) )
				return;

			// Every ranked equipment type prints the combined "Rare Valorite
			// Longsword" line just above Worth instead (AppendRankSummary), so it
			// must not also get this line up here.
			if ( PrintsRankSummary( item ) )
				return;

			LootTier tier = GetTier( item );

			if ( tier == LootTier.None )
				return;

			list.Add( 1072172, "{0}\t{1}", m_Hues[(int)tier], m_Names[(int)tier] );
		}

		// Combined "Rare Valorite Longsword" line: tier, material and item name on
		// one line, in the tier colour, printed immediately above the Worth row
		// (VendorValue.SendPropertiesTo calls this after the stat block).
		public static void AppendRankSummary( Item item, ObjectPropertyList list )
		{
			if ( !IsDisplayVisible() || item == null || item.Deleted )
				return;

			// Only real equipment prints the combined line. Identifier wrappers
			// (NotIdentified) inherit the wrapped item's tier but are not equipment,
			// so they keep the single plain tier line instead of a second
			// "Magic Uncommon Item" style line next to it.
			if ( !PrintsRankSummary( item ) )
				return;

			if ( item.Amount > 1 || IsArtefact( item ) )
				return;

			LootTier tier = GetTier( item );

			if ( tier == LootTier.None )
				return;

			// Item type only: the class's own Name (e.g. "bearskin cap", "quiver"),
			// never the generated name in ColorText1 and not the tiledata label
			// (shared/custom art resolves to things like "bear mask").
			string name = item.Name;

			if ( !HasText( name ) )
				name = CliLocTable.Lookup( item.LabelNumber );

			// Without usable text the line would read "Common " (a tier with no
			// noun), so print nothing at all rather than a fragment.
			if ( !HasText( name ) )
				return;

			string line = m_Names[(int)tier];
			string material = GetMaterialWord( item );

			if ( material != null )
				line = line + " " + TitleCase( material );

			line = line + " " + TitleCase( name );

			list.Add( 1072172, "{0}\t{1}", m_Hues[(int)tier], line );
		}

		// Every equipment type ItemRank ranks prints the combined line: weapons
		// (including bows), armour and shields, clothing (including hats), trinkets
		// (jewellery), instruments, quivers and spellbooks.
		private static bool PrintsRankSummary( Item item )
		{
			return item is BaseWeapon || item is BaseArmor || item is BaseClothing || item is BaseTrinket
				|| item is BaseInstrument || item is BaseQuiver || item is Spellbook;
		}

		// Exempt items stay outside the tier system completely: no tier line, no
		// combined rank line, no tier name tint, no tier label hue. Two ways in - a
		// class marker (quest rewards and other hand-authored uniques, see
		// ILootTierExempt) and the per-item Loot Tier switch in the Transmogrify picker,
		// which the player can flip for any single item.
		public static bool IsTierExempt( Item item )
		{
			if ( item == null || item.Deleted )
				return true;

			return item is ILootTierExempt || TransmogrifyRegistry.IsTierHidden( item );
		}

		// True when AppendRankSummary will actually print its line for this item and
		// viewer. Used to suppress other lines that repeat what the rank line now
		// carries (e.g. a spellbook's authored "<material> Bound" note).
		public static bool ShowsRankSummary( Item item )
		{
			return IsDisplayVisible()
				&& item != null && !item.Deleted
				&& item.Amount <= 1
				&& PrintsRankSummary( item )
				&& !IsArtefact( item )
				&& GetTier( item ) != LootTier.None;
		}

		private static string GetMaterialWord( Item item )
		{
			if ( !PrintsRankSummary( item ) )
				return null;

			// Always report the item's own material. A secondary material
			// (SubResource) is deliberately ignored here and never gets its own
			// tooltip line, so it must not suppress the real one either.
			int cliloc = CraftResources.GetClilocLowerCaseName( item.Resource );

			if ( cliloc <= 0 )
				return null;

			string word = CliLocTable.Lookup( cliloc );

			if ( !HasText( word ) )
				return null;

			// Spellbooks read "<material> Bound" (the phrase their old ColorText3
			// line carried), so it lives in the rank line instead.
			if ( item is Spellbook )
				word = word + " bound";

			return word;
		}

		// CliLocTable.Lookup returns an empty string for some custom/shared art and
		// item.Name can be blanked by renaming scripts, so blank text counts as
		// missing instead of producing "Common " or an empty header line.
		private static bool HasText( string text )
		{
			return text != null && text.Trim().Length > 0;
		}

		private static string TitleCase( string text )
		{
			if ( String.IsNullOrEmpty( text ) )
				return text;

			char[] chars = text.ToCharArray();
			bool start = true;

			for ( int i = 0; i < chars.Length; ++i )
			{
				if ( Char.IsWhiteSpace( chars[i] ) )
					start = true;
				else if ( start )
				{
					chars[i] = Char.ToUpper( chars[i] );
					start = false;
				}
			}

			return new string( chars );
		}

		public static LootTier GetTier( Item item )
		{
			if ( item == null || item.Deleted )
				return LootTier.None;

			// Outside a tooltip build there is nothing to share, so just compute.
			if ( m_Viewer == null )
				return CalculateTier( item );

			Dictionary<Item, LootTier> cache = m_TierCache;

			if ( cache == null )
				cache = m_TierCache = new Dictionary<Item, LootTier>( 4 );

			LootTier tier;

			if ( !cache.TryGetValue( item, out tier ) )
			{
				tier = CalculateTier( item );
				cache[item] = tier;
			}

			return tier;
		}

		private static LootTier CalculateTier( Item item )
		{
			// Quest rewards, other hand-authored uniques and items the picker's Loot
			// Tier switch has been turned off for are never ranked.
			if ( IsTierExempt( item ) )
				return LootTier.None;

			NotIdentified unknown = item as NotIdentified;

			if ( unknown != null )
				return GetTier( GetWrappedItem( unknown ) );

			if ( IsArtefact( item ) )
				return LootTier.Artefact;

			int power = GetPower( item );

			if ( power < 0 )
				return LootTier.None;

			LootTier tier = LootTier.Common;

			for ( int i = 2; i < m_PowerFloor.Length; ++i )
			{
				if ( power >= m_PowerFloor[i] )
					tier = (LootTier)i;
			}

			return tier;
		}

		// Power needed to enter a tier, and the power where the next tier begins.
		// Artefact is not power-based, so its floor is effectively unreachable.
		public static int GetFloor( LootTier tier )
		{
			if ( tier == LootTier.Artefact )
				return int.MaxValue;

			int index = (int)tier;

			if ( index < (int)LootTier.Common || index >= m_PowerFloor.Length )
				return 0;

			return m_PowerFloor[index];
		}

		public static int GetCeiling( LootTier tier )
		{
			int index = (int)tier + 1;

			if ( (int)tier < (int)LootTier.Common || index >= m_PowerFloor.Length )
				return int.MaxValue;

			return m_PowerFloor[index];
		}

		// Ground artefact names are drawn as single-click/overhead labels, which take
		// a real UO hue id. Artefact is the top loot tier, and this label follows the
		// tier display toggle.
		private const int ArtefactLabelHue = 0x0B54; // UO hue 2900

		public static bool IsArtefact( Item item )
		{
			if ( item == null || item.Deleted )
				return false;

			return item.ArtifactLevel != ArtifactLevel.None || HasArtifactRarity( item );
		}

		public static int GetLabelHue( Item item, Mobile viewer )
		{
			if ( item == null || item.Deleted || item.Parent != null || GetTier( item ) != LootTier.Artefact )
				return 0x3B2;

			PlayerMobile pm = viewer as PlayerMobile;

			if ( pm != null && !pm.Preferences.ShowLootTiers )
				return 0x3B2;

			return ArtefactLabelHue;
		}

		// Emits the item name as a rarity-coloured header line (cliloc 1072171 uses
		// the same <BASEFONT COLOR> markup the shard already renders for ColorText1).
		// Returns false when the item is not ranked, so the normal name path runs.
		public static bool TryAppendColoredName( Item item, ObjectPropertyList list )
		{
			if ( item == null || item.Amount > 1 )
				return false;

			// An authored/generated name (ColorText1) is already the header — Item.AddNameProperties
			// prints it, tinted by GetNameHue when tiers are on — so report the name as handled
			// without emitting, ranked or not. Without this, unidentified/coin-priced loot cloaks
			// (GetTier == None) fell through and printed a second, material-qualified name line
			// ("furry cloak") beneath the generated one. Blank text is not a header (see
			// Item.AddNameProperties), so it does not count here either.
			if ( HasText( item.ColorText1 ) )
				return true;

			if ( !IsDisplayVisible() )
				return false;

			LootTier tier = GetTier( item );

			if ( tier == LootTier.None )
				return false;

			return TryAppendName( item, list, m_Hues[(int)tier] );
		}

		private static bool TryAppendName( Item item, ObjectPropertyList list, string hue )
		{
			string name = item.Name;
			bool exceptional = false;

			if ( item is BaseArmor && ( (BaseArmor)item ).Quality == ArmorQuality.Exceptional )
				exceptional = true;
			else if ( item is BaseTrinket && ( (BaseTrinket)item ).Quality == TrinketQuality.Exceptional )
				exceptional = true;

			if ( !HasText( name ) )
				name = CliLocTable.Lookup( item.LabelNumber );

			// Without resolved text we cannot compose the name safely; fall back to
			// the normal naming path instead of showing raw cliloc tokens or a
			// blank header line.
			if ( !HasText( name ) )
				return false;

			// The header is now just the item's own name (plus the exceptional prefix);
			// the material word lives only on the combined rank line above Worth.
			if ( exceptional )
				name = "exceptional " + name;

			list.Add( 1072171, "{0}\t{1}", hue, name );

			return true;
		}

		// Tier hue used to tint header lines built from ColorText1/2 (quivers, etc.).
		// With Show Loot Tiers off, quivers switch to the default white name colour
		// so they match ordinary equipment; other authored ColorText hues are kept.
		public static string GetNameHue( Item item )
		{
			if ( m_Viewer == null )
				return null;

			if ( !IsDisplayEnabled( m_Viewer ) )
				return item is BaseQuiver ? "FFFFFF" : null;

			LootTier tier = GetTier( item );

			return tier == LootTier.None ? null : m_Hues[(int)tier];
		}

		// Returns -1 when the item is not ranked (not equipment, an artefact or a
		// CoinPrice oddity); artefacts get their tier directly in GetTier.
		public static int GetPower( Item item )
		{
			if ( item == null || item.Deleted )
				return -1;

			// Hand-authored uniques and items opted out in the Transmogrify picker are
			// never priced or ranked by the tier system.
			if ( IsTierExempt( item ) )
				return -1;

			// Unidentified loot is a locked NotIdentified container around the real
			// item, so rank the wrapped equipment and let its tier line (and name
			// hue) show even though the wrapper itself is not equipment.
			NotIdentified unknown = item as NotIdentified;

			if ( unknown != null )
				return GetPower( GetWrappedItem( unknown ) );

			if ( item.ArtifactLevel != ArtifactLevel.None )
				return -1;

			if ( item.NotIdentified || item.CoinPrice > 0 )
				return -1;

			if ( !IsEquipment( item ) )
				return -1;

			if ( HasArtifactRarity( item ) )
				return -1;

			// Same weights the vendor price uses, with the base price removed.
			// AddUpBenefits floors the value at 1, so drop that floor as well.
			int power = ItemInformation.AddUpBenefits( item, 0, false, false );

			if ( power <= 1 )
				power = 0;
			else
				power -= 1;

			// Self repair is a convenience property, but its gold weight is 100 per
			// point (up to 5). Credit at most one point so a utility-only roll cannot
			// outrank a genuine combat roll.
			int repair = 0;

			if ( item is BaseWeapon )
				repair = ( (BaseWeapon)item ).WeaponAttributes.SelfRepair;
			else if ( item is BaseArmor )
				repair = ( (BaseArmor)item ).ArmorAttributes.SelfRepair;
			else if ( item is BaseClothing )
				repair = ( (BaseClothing)item ).ClothingAttributes.SelfRepair;

			if ( repair > 1 )
				power -= ( repair - 1 ) * 100;

			if ( power < 0 )
				power = 0;

			// Material: 1.00 for iron/base, rising with the rarer ores and woods.
			double material = CraftResources.GetGold( item.Resource );

			if ( material > 1.0 )
				power += (int)( ( material - 1.0 ) * 30.0 );

			return (int)( power * GetQualityFactor( item ) );
		}

		private static Item GetWrappedItem( NotIdentified unknown )
		{
			foreach ( Item item in unknown.Items )
				return item;

			return null;
		}

		private static bool IsEquipment( Item item )
		{
			return item is BaseWeapon
				|| item is BaseArmor
				|| item is BaseTrinket
				|| item is BaseQuiver
				|| item is BaseClothing
				|| item is BaseInstrument
				|| item is Spellbook;
		}

		private static bool HasArtifactRarity( Item item )
		{
			if ( item is BaseWeapon )
				return ( (BaseWeapon)item ).ArtifactRarity > 0;

			if ( item is BaseArmor )
				return ( (BaseArmor)item ).ArtifactRarity > 0;

			if ( item is BaseClothing )
				return ( (BaseClothing)item ).ArtifactRarity > 0;

			return false;
		}

		private static double GetQualityFactor( Item item )
		{
			if ( item is BaseArmor )
			{
				ArmorQuality quality = ( (BaseArmor)item ).Quality;

				if ( quality == ArmorQuality.Low )
					return 0.85;

				if ( quality == ArmorQuality.Exceptional )
					return 1.15;
			}
			else if ( item is BaseWeapon )
			{
				WeaponQuality quality = ( (BaseWeapon)item ).Quality;

				if ( quality == WeaponQuality.Low )
					return 0.85;

				if ( quality == WeaponQuality.Exceptional )
					return 1.15;
			}
			else if ( item is BaseClothing )
			{
				ClothingQuality quality = ( (BaseClothing)item ).Quality;

				if ( quality == ClothingQuality.Low )
					return 0.85;

				if ( quality == ClothingQuality.Exceptional )
					return 1.15;
			}
			else if ( item is BaseQuiver )
			{
				ClothingQuality quality = ( (BaseQuiver)item ).Quality;

				if ( quality == ClothingQuality.Low )
					return 0.85;

				if ( quality == ClothingQuality.Exceptional )
					return 1.15;
			}
			else if ( item is BaseInstrument )
			{
				InstrumentQuality quality = ( (BaseInstrument)item ).Quality;

				if ( quality == InstrumentQuality.Low )
					return 0.85;

				if ( quality == InstrumentQuality.Exceptional )
					return 1.15;
			}

			return 1.0;
		}
	}
}
