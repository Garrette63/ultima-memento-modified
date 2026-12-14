using System;
using Server;
using Server.Items;
using Server.Misc;
using Server.Mobiles;
using Server.Network;

namespace Server.Gumps
{
	// Displays the stats of a live creature henchman (HenchmanMonster). The layout
	// mirrors HenchmanInfoGump row for row, so the owner reads the same panel for
	// either kind of henchman. Creature henchmen cannot swap equipment, so their
	// resistances are shown as totals only and their damage comes from the
	// stat-scaled BaseCreature range; every row the human panel fills with a stat
	// a creature henchman does not have is drawn as a line of seven dashes, so
	// the rows both panels share stay aligned.
	public class HenchmanCreatureInfoGump : Gump
	{
		// Tooltips name the source of each value, worded like the human henchman
		// panel but adjusted for how creature henchmen are built.
		private const string TooltipStats = "Determined by class role, with a bonus based on skill level.";
		private const string TooltipResist = "Determined by skill level, with a bonus based on your attributes.";
		private const string TooltipBandages = "Used to heal.";
		private const string TooltipHits = "Determined by strength.";
		private const string TooltipStamina = "Determined by dexterity.";
		private const string TooltipMana = "Determined by intelligence.";
		private const string TooltipRegen = "Determined by skill level.";
		private const string TooltipTime = "One minute per 5 gold worth of payment, maximum six hours.";
		private const string TooltipBaseDamage = "Determined by your attributes.";
		private const string TooltipSwingSpeed = "Determined by dexterity.";
		private const string TooltipSkillLevel = "Determined by your highest primary skill.";

		// Stands in for a human-panel row that shows a gear-based stat (hit chance,
		// cast speed, ...) a creature henchman does not have.
		private const string MissingStatMarker = "-------";
		private const string MissingStatTooltip = "N/A";

		public HenchmanCreatureInfoGump( Mobile henchman, Mobile from ) : base( 50, 50 )
		{
			if ( henchman == null || henchman.Deleted || from == null )
				return;

			// Stats, skills and resistances are seeded when the deed creates the
			// henchman. Re-derive them from the owner here, so the panel always
			// shows the owner's current training (and the gump is the only path
			// that opens this one).
			HenchmanFunctions.RefreshFromOwner( henchman );

			int skillRegen = ( henchman is HenchmanMonster ? ((HenchmanMonster)henchman).SkillRegenBonus : 0 );

			from.SendSound( 0x4A );

			Closable = true;
			Disposable = true;
			Dragable = true;
			Resizable = false;

			AddPage( 0 );

			int img = 11420;
			string color = "#E4E377";

			AddImage( 1, 1, img, Server.Misc.PlayerSettings.GetGumpHue( from ) );

			string name = henchman.Name;

			if ( !string.IsNullOrEmpty( henchman.Title ) )
				name = name + " " + henchman.Title;

			name = ( name ?? "creature henchman" ).ToUpper();

			AddHtml( 15, 15, 400, 20, @"<BODY><BASEFONT Color=" + color + ">" + name + "</BASEFONT></BODY>", (bool)false, (bool)false );

			AddButton( 667, 12, 4017, 4017, 0, GumpButtonType.Reply, 0 );

			BaseWeapon weapon = henchman.Weapon as BaseWeapon;
			TimeSpan SwingSpeed = ( weapon == null ? TimeSpan.Zero : weapon.GetDelay( henchman ) );
			if ( SwingSpeed > TimeSpan.FromSeconds( 100 ) ) { SwingSpeed = TimeSpan.FromSeconds( 100 ); }

			var colAB = new YPosition( 80, 35 );

			AddStatLine( 20, 135, 80, "Strength", FormatStat( henchman.RawStr, henchman.Str - henchman.RawStr ), TooltipStats, color, colAB );
			AddStatLine( 20, 135, 80, "Dexterity", FormatStat( henchman.RawDex, henchman.Dex - henchman.RawDex ), TooltipStats, color, colAB );
			AddStatLine( 20, 135, 80, "Intelligence", FormatStat( henchman.RawInt, henchman.Int - henchman.RawInt ), TooltipStats, color, colAB );
			AddStatLine( 20, 135, 80, "Physical Resist", string.Format( "{0}", GetResistance( henchman, ResistanceType.Physical ) ), TooltipResist, color, colAB );
			AddStatLine( 20, 135, 80, "Fire Resist", string.Format( "{0}", GetResistance( henchman, ResistanceType.Fire ) ), TooltipResist, color, colAB );
			AddStatLine( 20, 135, 80, "Cold Resist", string.Format( "{0}", GetResistance( henchman, ResistanceType.Cold ) ), TooltipResist, color, colAB );
			AddStatLine( 20, 135, 80, "Poison Resist", string.Format( "{0}", GetResistance( henchman, ResistanceType.Poison ) ), TooltipResist, color, colAB );
			AddStatLine( 20, 135, 80, "Energy Resist", string.Format( "{0}", GetResistance( henchman, ResistanceType.Energy ) ), TooltipResist, color, colAB );
			AddStatLine( 20, 135, 80, "Bandages", string.Format( "{0}", henchman.Hunger ), TooltipBandages, color, colAB );

			// Hits, stamina, mana and their regeneration sit in the second column,
			// where the human henchman panel puts them.
			var colCD = new YPosition( 80, 35 );

			AddStatLine( 260, 375, 80, "Hits", FormatStat( henchman.Hits - AosAttributes.GetValue( henchman, AosAttribute.BonusHits ), AosAttributes.GetValue( henchman, AosAttribute.BonusHits ) ), TooltipHits, color, colCD );
			AddStatLine( 260, 375, 80, "Stamina", FormatStat( henchman.Stam - AosAttributes.GetValue( henchman, AosAttribute.BonusStam ), AosAttributes.GetValue( henchman, AosAttribute.BonusStam ) ), TooltipStamina, color, colCD );
			AddStatLine( 260, 375, 80, "Mana", FormatStat( henchman.Mana - AosAttributes.GetValue( henchman, AosAttribute.BonusMana ), AosAttributes.GetValue( henchman, AosAttribute.BonusMana ) ), TooltipMana, color, colCD );
			AddStatLine( 260, 375, 80, "Hits Regen", string.Format( "{0}", skillRegen ), TooltipRegen, color, colCD );
			AddStatLine( 260, 375, 80, "Stamina Regen", string.Format( "{0}", skillRegen ), TooltipRegen, color, colCD );
			AddStatLine( 260, 375, 80, "Mana Regen", string.Format( "{0}", skillRegen ), TooltipRegen, color, colCD );

			// Low Mana only appears on the human panel when the shard enables the
			// cap, so the placeholder is conditional too and the rows stay aligned.
			if ( MyServerSettings.LowerMana() > 0 )
				AddMissingStatLine( 260, color, colCD );

			AddMissingStatLine( 260, color, colCD ); // Spell Damage + : creature damage is not spell based.

			AddStatLine( 260, 375, 80, "Time Remaining", string.Format( "{0} minutes", (int)( henchman.Fame / 5 ) ), TooltipTime, color, colCD );

			BaseCreature creature = henchman as BaseCreature;
			int damageMin = ( creature == null ? 0 : creature.DamageMin );
			int damageMax = ( creature == null ? 0 : creature.DamageMax );
			if ( damageMin < 0 ) { damageMin = 0; }
			if ( damageMax < 0 ) { damageMax = 0; }

			var colEF = new YPosition( 80, 35 );

			AddMissingStatLine( 500, color, colEF ); // Hit Chance : no equipment, so no weapon hit bonus.
			AddMissingStatLine( 500, color, colEF ); // Defend Chance : no equipment, so no defence bonus.

			AddStatLine( 500, 615, 80, "Swing Speed", string.Format( "{0}s", new DateTime( SwingSpeed.Ticks ).ToString( "s.ff" ) ), TooltipSwingSpeed, color, colEF );

			AddMissingStatLine( 500, color, colEF ); // Swing Speed + : no equipment to speed the swing up.

			// Base Damage takes the place of the human panel's Damage Increase: it is
			// the creature henchman's single damage readout.
			AddStatLine( 500, 615, 80, "Base Damage", string.Format( "{0} - {1}", damageMin, damageMax ), TooltipBaseDamage, color, colEF );

			AddMissingStatLine( 500, color, colEF ); // Reflect Damage : no equipment, so no reflection.
			AddMissingStatLine( 500, color, colEF ); // Fast Cast : no equipment, so no faster casting.
			AddMissingStatLine( 500, color, colEF ); // Cast Recovery : no equipment, so no faster recovery.

			AddStatLine( 500, 615, 80, "Skill Level", string.Format( "{0:F1}", HenchmanFunctions.GetOwnerSkill( from ) ), TooltipSkillLevel, color, colEF );
		}

		// Draws the placeholder row used where the human henchman panel shows a stat
		// this creature does not have. It advances the column exactly like a real
		// stat line, so the rows below it stay in step with that panel, and it
		// answers "N/A" if the owner hovers it.
		private void AddMissingStatLine( int labelX, string color, YPosition yPos )
		{
			int currentY = yPos.Next();
			AddHtml( labelX, currentY, 200, 20, @"<BODY><BASEFONT Color=" + color + ">" + MissingStatMarker + "</BASEFONT></BODY>", false, false );
			AddTooltip( MissingStatTooltip );
		}

		// Creature henchmen cannot wear gear, so the "+ N" part of a stat line is
		// normally zero. Show the plain value then, and keep the split only when
		// a bonus (a GM stat mod, a resist effect) actually exists.
		private static string FormatStat( int baseValue, int bonus )
		{
			if ( bonus == 0 )
				return baseValue.ToString();

			return string.Format( "{0} + {1}", baseValue, bonus );
		}

		private static int GetResistance( Mobile m, ResistanceType type )
		{
			switch ( type )
			{
				case ResistanceType.Physical: return m.PhysicalResistance;
				case ResistanceType.Fire: return m.FireResistance;
				case ResistanceType.Cold: return m.ColdResistance;
				case ResistanceType.Poison: return m.PoisonResistance;
				case ResistanceType.Energy: return m.EnergyResistance;
			}

			return 0;
		}

		private class YPosition
		{
			public int Current { get; set; }
			public int LineHeight { get; private set; }

			public YPosition( int startY, int lineHeight )
			{
				Current = startY;
				LineHeight = lineHeight;
			}

			public int Next()
			{
				int currentY = Current;
				Current += LineHeight;
				return currentY;
			}
		}

		private void AddStatLine( int labelX, int valueX, int width, string label, string value, string tooltip, string color, YPosition yPos )
		{
			int currentY = yPos.Next();
			AddHtml( labelX, currentY, 200, 20, @"<BODY><BASEFONT Color=" + color + ">" + label + "</BASEFONT></BODY>", false, false );
			if ( !string.IsNullOrEmpty( tooltip ) )
				AddTooltip( tooltip );
			AddHtml( valueX, currentY, width, 20, @"<BODY><BASEFONT Color=" + color + "><div align=right>" + value + "</div></BASEFONT></BODY>", false, false );
		}

		public override void OnResponse( NetState sender, RelayInfo info )
		{
			if ( sender.Mobile != null )
				sender.Mobile.SendSound( 0x4A );
		}
	}
}
