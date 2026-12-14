using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using Server;

namespace Server.Items
{
	// Remembers what a transmogrified item looked like before it was changed, so the
	// original can be put back later.
	//
	// The record lives in Saves/Transmogrify/Originals.xml - one row per item, keyed
	// by serial, holding the ItemID and hue it had when its baseline was first
	// recorded (by Apply or by the first Revert). Stale rows are dropped when the
	// world loads, not while it saves: World.FindItem can be blind to items during
	// a save, and pruning there silently threw away live rows. A revert KEEPS its
	// row, so the art that was logged as the original stays available to every
	// later revert.
	public static class TransmogrifyRegistry
	{
		private class Original
		{
			public int ItemID;
			public int Hue;

			// The item's name when the baseline was taken. NameIsDefault marks a
			// look whose visible name came from the class/default or the base art
			// rather than a stored custom name; Revert must clear the stored name
			// in that case instead of writing the label back as a custom one.
			public string Name;
			public bool HasName;
			public bool NameIsDefault;

			// The player renamed this item through the picker and the rename is
			// still in force. Gift artefacts re-apply their template name every
			// time they are lifted (Arty.setArtifact), which would otherwise undo
			// the rename the moment the item is moved.
			public bool Renamed;

			// An authored ColorText1 caption, when the item had one. That caption
			// is the line the tooltip actually shows, so a rename clears it; Revert
			// puts the original caption back.
			public string Caption;
			public bool HasCaption;

			// Weapons only: the hit and miss sounds in force when this baseline was
			// recorded. A reshape now borrows the chosen art's sounds, so Revert
			// needs the original pair to give the item its own voice back.
			public bool HasSounds;
			public int HitSound;
			public int MissSound;

			// Set from the picker's "Loot Tier" switch: the item keeps its own look
			// and stats but is left out of the loot-tier display (no tier line, no
			// combined rank line, no tier name tint, no tier label hue).
			public bool TierHidden;
		}

		private static readonly Dictionary<int, Original> m_Table = new Dictionary<int, Original>();

		private static string FilePath
		{
			get
			{
				return Path.Combine( Core.BaseDirectory, Path.Combine( "Saves", Path.Combine( "Transmogrify", "Originals.xml" ) ) );
			}
		}

		// The core runs Configure() before World.Load() and Initialize() after it.
		// World.Load() fires EventSink.WorldLoad at its very end, so subscribing to
		// it from Initialize() is too late: on every startup the hook never fired,
		// the file was never read back, and the first save then wrote the empty
		// in-memory table over it - which is why a rename did not survive a
		// restart. Subscribe here so the startup load is actually seen.
		public static void Configure()
		{
			EventSink.WorldLoad += new WorldLoadEventHandler( OnWorldLoad );
			EventSink.WorldSave += new WorldSaveEventHandler( OnWorldSave );
		}

		private static bool m_RecoveryPending;

		public static void Initialize()
		{
			// Initialize() runs after World.Load() has completed, so this is the
			// first point at which the rename recovery may safely build the template
			// items it compares against.
			if ( m_RecoveryPending )
			{
				m_RecoveryPending = false;

				RunRecovery();
			}
		}

		public static bool Has( Item item )
		{
			return item != null && m_Table.ContainsKey( item.Serial.Value );
		}

		// Looks up the art the item had when its baseline was recorded. False when
		// nothing is recorded, so the caller keeps the item's current appearance.
		public static bool TryGetOriginal( Item item, out int itemID )
		{
			itemID = 0;

			if ( item == null )
				return false;

			Original original;

			if ( !m_Table.TryGetValue( item.Serial.Value, out original ) )
				return false;

			itemID = original.ItemID;

			return true;
		}

		// The name recorded with the baseline. False when the row predates name
		// tracking (or no row exists), in which case the caller shows the item's
		// current label instead.
		public static bool TryGetOriginalName( Item item, out string name )
		{
			name = null;

			if ( item == null )
				return false;

			Original original;

			if ( !m_Table.TryGetValue( item.Serial.Value, out original ) || ( !original.HasName && !original.HasCaption ) )
				return false;

			name = original.HasCaption ? original.Caption : original.Name;

			return true;
		}

		// True when the item currently carries a name the player set through the
		// picker. Arty.setArtifact consults this on every lift of a gift artefact,
		// because its template-name repair would otherwise undo the rename the
		// moment the item is moved. The flag is stored with the row and upgraded
		// for rows written by older builds in Load.
		public static bool IsRenamed( Item item )
		{
			if ( item == null || item.Deleted )
				return false;

			Original original;

			return m_Table.TryGetValue( item.Serial.Value, out original ) && original.Renamed;
		}

		// Records whether the item's current name was authored by the player
		// through the picker. Apply calls it before writing the new name, so a
		// missing row still captures the pre-rename name; Revert clears it when
		// it puts the recorded name back.
		public static void SetRenamed( Item item, bool renamed )
		{
			if ( item == null || item.Deleted )
				return;

			Original original;

			if ( !m_Table.TryGetValue( item.Serial.Value, out original ) )
			{
				if ( !renamed )
					return; // nothing stored, nothing to flag

				Remember( item );

				if ( !m_Table.TryGetValue( item.Serial.Value, out original ) )
					return;
			}

			original.Renamed = renamed;
		}

		// Creates the record for an item whose row was lost while its renamed Name
		// survived (the old prune-at-save path could empty the file before this
		// build). The name the class template would use is planted as the original,
		// so a lift keeps the player's name and Revert can still put the artefact's
		// own name back. False when a row already exists.
		public static bool RecoverRename( Item item, string originalName )
		{
			if ( item == null || item.Deleted || string.IsNullOrEmpty( originalName ) )
				return false;

			int serial = item.Serial.Value;

			if ( m_Table.ContainsKey( serial ) )
				return false;

			Original original = new Original();

			original.ItemID = item.ItemID;
			original.Hue = item.Hue;
			original.HasName = true;
			original.Name = originalName;
			original.NameIsDefault = false;
			original.Renamed = true;

			m_Table[serial] = original;

			return true;
		}

		// What the tooltip shows as the item's name: an authored caption wins,
		// then the stored/default Name, then the base-art label. Mirrors
		// TransmogrifyGump.VisibleName so the load-time upgrade below sees the
		// same text the player does.
		private static string VisibleName( Item item )
		{
			if ( item == null )
				return "";

			if ( !string.IsNullOrEmpty( item.ColorText1 ) && item.ColorText1.Trim().Length > 0 )
				return item.ColorText1;

			if ( !string.IsNullOrEmpty( item.Name ) )
				return item.Name;

			return TransmogrifyCatalog.BaseName( item );
		}

		// True when the item's visible name no longer matches the one captured
		// with the baseline. Used once, at load, to upgrade rows written before
		// the Renamed flag existed: any such rename must survive a lift.
		private static bool NameDiffersFromRecord( Item item, Original original )
		{
			string recorded = original.HasCaption ? original.Caption : original.Name;

			if ( string.IsNullOrEmpty( recorded ) )
				return false;

			return !string.Equals( VisibleName( item ), recorded, StringComparison.Ordinal );
		}

		public static int Count
		{
			get { return m_Table.Count; }
		}

		// True when the picker's Loot Tier switch has been turned off for this item.
		public static bool IsTierHidden( Item item )
		{
			if ( item == null )
				return false;

			Original original;

			return m_Table.TryGetValue( item.Serial.Value, out original ) && original.TierHidden;
		}

		// Turns the loot tier display off (or back on) for one item. The flag rides on
		// the same row as the original appearance record, so it saves with it - no
		// extra file and no core change.
		public static void SetTierHidden( Item item, bool hidden )
		{
			if ( item == null || item.Deleted )
				return;

			Original original;

			if ( !m_Table.TryGetValue( item.Serial.Value, out original ) )
			{
				if ( !hidden )
					return; // nothing stored, nothing to turn back on

				// Remember captures the current art, which is the right baseline for a
				// later Revert as well.
				Remember( item );

				if ( !m_Table.TryGetValue( item.Serial.Value, out original ) )
					return;
			}

			if ( original.TierHidden == hidden )
				return;

			original.TierHidden = hidden;

			// Persist immediately, like a first Revert does, so the switch survives a
			// crash before the next world save. Save never prunes, so the row we
			// just made can never be mistaken for stale.
			try
			{
				Save();
			}
			catch ( Exception ex )
			{
				Console.WriteLine( "[Transmogrify] saving the loot tier switch failed: {0}", ex );
			}
		}

		// Records the item's current visuals as its original - unless one is already
		// stored, because the first recorded look is the real original. Apply and the
		// first Revert both call this, whichever comes first.
		public static void Remember( Item item )
		{
			if ( item == null || item.Deleted )
				return;

			int serial = item.Serial.Value;

			if ( m_Table.ContainsKey( serial ) )
				return;

			Original original = new Original();

			original.ItemID = item.ItemID;
			original.Hue = item.Hue;

			// The name is part of the look too. `Item.Name` also returns a class's
			// DefaultName, which must be cleared rather than written back as a
			// custom name on Revert; a truly nameless item is shown by its base art
			// name, so record that label for the picker while marking it implicit.
			string name = item.Name;

			original.HasName = true;
			original.NameIsDefault = string.IsNullOrEmpty( name ) || name == item.DefaultName;
			original.Name = string.IsNullOrEmpty( name ) ? TransmogrifyCatalog.BaseName( item ) : name;

			string caption = item.ColorText1;

			original.HasCaption = !string.IsNullOrEmpty( caption ) && caption.Trim().Length > 0;
			original.Caption = original.HasCaption ? caption : null;

			// Capture a weapon's voice before the art changes; the new art's
			// HitSound/MissSound is written over it on Apply.
			BaseWeapon weapon = item as BaseWeapon;

			if ( weapon != null )
			{
				original.HasSounds = true;
				original.HitSound = weapon.HitSound;
				original.MissSound = weapon.MissSound;
			}

			m_Table[serial] = original;
		}

		// Returns the recorded original art, recording the item's current art first
		// when nothing is stored yet. This is what lets Revert work the first time on
		// an item that has no row (one that predates the record, or whose original was
		// never captured): the look it has at that moment becomes the saved baseline.
		public static int EnsureOriginal( Item item )
		{
			if ( item == null || item.Deleted )
				return 0;

			Original original;

			if ( m_Table.TryGetValue( item.Serial.Value, out original ) )
				return original.ItemID;

			Remember( item );

			// Persist the baseline now rather than waiting for the next world save:
			// this is the one case where the row is created by Revert itself. Save
			// never prunes, so the row we just made can never be mistaken for stale.
			try
			{
				Save();
			}
			catch ( Exception ex )
			{
				Console.WriteLine( "[Transmogrify] saving the first Revert's original failed: {0}", ex );
			}

			return item.ItemID;
		}

		// Puts the recorded visuals back. The row is kept: the item is now showing the
		// art that was logged as its original, and any later transmog must still revert
		// to that same look. False when the item has nothing recorded.
		public static bool Revert( Item item )
		{
			if ( item == null || item.Deleted )
				return false;

			int serial = item.Serial.Value;

			Original original;

			if ( !m_Table.TryGetValue( serial, out original ) )
				return false;

			// Only the art is put back. Transmogging never changes the hue, so the one
			// we captured can only differ if the player dyed the item afterwards - and
			// a revert must not undo their own dye work.
			TransmogrifyTool.SetAppearance( item, original.ItemID );

			// A weapon also gets its own strike and miss sounds back. Rows written
			// before sounds were tracked carry no pair; their item was never given
			// another art's voice, so there is nothing to undo.
			if ( original.HasSounds )
				TransmogrifyTool.SetWeaponSounds( item, original.HitSound, original.MissSound );

			// The name is restored with the art. A recorded implicit name clears the
			// custom name instead of writing the label back, so DefaultName classes
			// and truly nameless items return to exactly what they had. Rows written
			// before names were tracked leave the current name alone.
			if ( original.HasName )
			{
				item.Name = original.NameIsDefault ? null : original.Name;

				// The recorded name is back, so the item no longer carries a
				// player-authored name that a later lift must protect.
				original.Renamed = false;
			}

			// Put an authored caption back too; the rename cleared it so the Name
			// line would be the visible one.
			if ( original.HasCaption )
				item.ColorText1 = string.IsNullOrEmpty( original.Caption ) ? null : original.Caption;

			return true;
		}

		private static void OnWorldLoad()
		{
			Load();

			// WorldLoad is fired from inside World.Load, before it clears its loading
			// flag. Creating and deleting a template item there would only queue the
			// delete, so hand that half to Initialize(); a later world load while the
			// shard is already running can do it immediately.
			if ( World.Loading )
				m_RecoveryPending = true;
			else
				RunRecovery();
		}

		private static void RunRecovery()
		{
			try
			{
				RecoverLostRenames();
			}
			catch ( Exception ex )
			{
				Console.WriteLine( "[Transmogrify] recovering lost renames failed: {0}", ex );
			}
		}

		private static void OnWorldSave( WorldSaveEventArgs e )
		{
			try
			{
				// Never prune here. A world save is exactly when World.FindItem can
				// be blind to live items (the save strategy has already walked the
				// world and items may be between containers), and the old
				// prune-at-save path emptied this file while the items themselves
				// were still saved. Load drops genuinely stale rows instead, once
				// the world is fully in memory.
				Save();
			}
			catch ( Exception ex )
			{
				Console.WriteLine( "[Transmogrify] saving the originals failed: {0}", ex );
			}
		}

		private static void Load()
		{
			m_Table.Clear();

			string path = FilePath;

			if ( !File.Exists( path ) )
				return;

			try
			{
				XmlDocument doc = new XmlDocument();
				doc.Load( path );

				XmlElement root = doc["transmogrify"];

				if ( root == null )
					return;

				int dropped = 0;

				foreach ( XmlElement node in root.GetElementsByTagName( "item" ) )
				{
					int serial = ParseInt( node.GetAttribute( "serial" ) );
					int itemID = ParseInt( node.GetAttribute( "id" ) );
					int hue = ParseInt( node.GetAttribute( "hue" ) );

					if ( serial == 0 || itemID <= 0 )
						continue;

					// the item may have been deleted since the file was written
					Item item = World.FindItem( (Serial) serial );

					if ( item == null )
					{
						dropped++;
						continue;
					}

					Original original = new Original();

					original.ItemID = itemID;
					original.Hue = hue;
					original.TierHidden = IsTrue( node.GetAttribute( "tier" ) );

					// Rows written before names were tracked have no name attribute;
					// their item never had a name borrowed, so Revert leaves it alone.
					if ( node.HasAttribute( "name" ) )
					{
						original.HasName = true;
						original.Name = node.GetAttribute( "name" );
						original.NameIsDefault = IsTrue( node.GetAttribute( "namedefault" ) );

						// A hand-edited or truncated empty name is implicit by nature.
						if ( string.IsNullOrEmpty( original.Name ) )
							original.NameIsDefault = true;
					}

					// A caption is only written when the item had an authored one.
					if ( node.HasAttribute( "caption" ) )
					{
						original.HasCaption = true;
						original.Caption = node.GetAttribute( "caption" );

						if ( string.IsNullOrEmpty( original.Caption ) )
							original.HasCaption = false;
					}

					// The rename flag is authoritative when written. Files from
					// builds that predate it have no attribute, so upgrade the row
					// here: a visible name that no longer matches the recorded one
					// means the player had already renamed the item.
					if ( node.HasAttribute( "renamed" ) )
						original.Renamed = IsTrue( node.GetAttribute( "renamed" ) );
					else
						original.Renamed = NameDiffersFromRecord( item, original );

					// Rows written before sounds were tracked carry neither attribute;
					// their item never borrowed another art's voice, so there is
					// nothing to restore and HasSounds stays false.
					string hit = node.GetAttribute( "hit" );
					string miss = node.GetAttribute( "miss" );

					if ( !string.IsNullOrEmpty( hit ) || !string.IsNullOrEmpty( miss ) )
					{
						original.HasSounds = true;
						original.HitSound = ParseInt( hit );
						original.MissSound = ParseInt( miss );
					}

					m_Table[serial] = original;
				}

				Console.WriteLine( "[Transmogrify] {0} original appearance(s) loaded from Saves/Transmogrify/Originals.xml{1}.",
					m_Table.Count, dropped > 0 ? " (" + dropped + " stale row(s) dropped)" : "" );
			}
			catch ( Exception ex )
			{
				Console.WriteLine( "[Transmogrify] loading Saves/Transmogrify/Originals.xml failed: {0}", ex );
			}
		}

		// Repairs records lost by older builds. A gift artefact whose saved name no
		// longer matches the name its class gives a fresh instance was renamed by a
		// player (transmog, or an appearance tool allowed by S_ChangeArtyLook) while
		// its row was missing: plant the template name as the original and mark it
		// renamed, so the lift repair leaves the name alone and Revert still knows
		// what to restore.
		//
		// Runs once per world load, after every row is loaded and the world is fully
		// in memory. The item list is copied first because building a template item
		// registers it in World.Items.
		private static void RecoverLostRenames()
		{
			List<Item> items = new List<Item>( World.Items.Values );
			Dictionary<Type, string> templates = new Dictionary<Type, string>();

			int recovered = 0;

			for ( int i = 0; i < items.Count; i++ )
			{
				Item item = items[i];

				if ( item == null || item.Deleted || item.ArtifactLevel <= ArtifactLevel.None || !( item is IGiftable ) )
					continue;

				if ( string.IsNullOrEmpty( item.Name ) || m_Table.ContainsKey( item.Serial.Value ) )
					continue;

				string template = TemplateName( item.GetType(), templates );

				if ( template == null || string.Equals( item.Name, template, StringComparison.Ordinal ) )
					continue;

				if ( RecoverRename( item, template ) )
					recovered++;
			}

			if ( recovered == 0 )
				return;

			Console.WriteLine( "[Transmogrify] recovered {0} renamed artefact{1} whose record was missing.", recovered, recovered == 1 ? "" : "s" );

			try
			{
				Save();
			}
			catch ( Exception ex )
			{
				Console.WriteLine( "[Transmogrify] saving recovered renames failed: {0}", ex );
			}
		}

		// The name a fresh instance of the item's class gets from its constructor.
		// Cached per type because this walks every item in the world.
		private static string TemplateName( Type type, Dictionary<Type, string> cache )
		{
			string name;

			if ( cache.TryGetValue( type, out name ) )
				return name;

			name = null;

			Item template = null;

			try
			{
				template = Activator.CreateInstance( type ) as Item;

				if ( template != null && !template.Deleted )
					name = template.Name;
			}
			catch
			{
				// A class that cannot be built cannot be recovered.
			}
			finally
			{
				if ( template != null && !template.Deleted )
					template.Delete();
			}

			cache[type] = name;

			return name;
		}

		// Every row is written, always. Stale rows are dropped by Load once the world
		// is fully in memory; pruning here is what emptied this file during a save.
		private static void Save()
		{
			string path = FilePath;
			string dir = Path.GetDirectoryName( path );

			if ( !string.IsNullOrEmpty( dir ) && !Directory.Exists( dir ) )
				Directory.CreateDirectory( dir );

			// written to a side file and swapped in, so a half-written save can never
			// replace a good file
			string tmp = path + ".tmp";

			XmlTextWriter xml = new XmlTextWriter( tmp, System.Text.Encoding.UTF8 );

			try
			{
				xml.Formatting = Formatting.Indented;
				xml.Indentation = 2;

				xml.WriteStartDocument( true );
				xml.WriteStartElement( "transmogrify" );

				foreach ( KeyValuePair<int, Original> kv in m_Table )
				{
					xml.WriteStartElement( "item" );
					xml.WriteAttributeString( "serial", "0x" + kv.Key.ToString( "X8" ) );
					xml.WriteAttributeString( "id", "0x" + kv.Value.ItemID.ToString( "X4" ) );
					xml.WriteAttributeString( "hue", kv.Value.Hue.ToString() );

					// The name is part of the baseline. `namedefault` records that
					// the visible name was implicit, so Revert clears rather than
					// writes it back; the label is kept for the picker's ORIGINAL pane.
					if ( kv.Value.HasName )
					{
						xml.WriteAttributeString( "name", kv.Value.Name ?? "" );

						if ( kv.Value.NameIsDefault )
							xml.WriteAttributeString( "namedefault", "true" );
					}

					// The authored caption, when there was one; a rename clears it
					// and Revert restores it from this attribute.
					if ( kv.Value.HasCaption )
						xml.WriteAttributeString( "caption", kv.Value.Caption ?? "" );

					// The sound pair exists only for weapons whose baseline captured
					// it; decimal keeps a -1 (class default) readable. Rows from
					// before this was tracked simply have neither attribute.
					if ( kv.Value.HasSounds )
					{
						xml.WriteAttributeString( "hit", kv.Value.HitSound.ToString() );
						xml.WriteAttributeString( "miss", kv.Value.MissSound.ToString() );
					}

					// only written when the picker's Loot Tier switch is off, so the
					// file stays exactly as it was for everything else
					if ( kv.Value.TierHidden )
						xml.WriteAttributeString( "tier", "off" );

					// Written for every row so a rename the player later cleared
					// stays cleared: without the attribute, Load would treat the
					// row as one from an older build and compare names again.
					xml.WriteAttributeString( "renamed", kv.Value.Renamed ? "true" : "false" );

					xml.WriteEndElement();
				}

				xml.WriteEndElement();
				xml.WriteEndDocument();
			}
			finally
			{
				xml.Close();
			}

			if ( File.Exists( path ) )
				File.Copy( tmp, path, true );
			else
				File.Move( tmp, path );

			if ( File.Exists( tmp ) )
				File.Delete( tmp );
		}

		// The tier attribute is only written when the switch is off ("tier=\"off\"").
		// Other spellings are accepted so a hand-edited file still loads.
		private static bool IsTrue( string value )
		{
			if ( string.IsNullOrEmpty( value ) )
				return false;

			return value == "off" || value == "1" || string.Compare( value, "true", true ) == 0;
		}

		private static int ParseInt( string value )
		{
			if ( string.IsNullOrEmpty( value ) )
				return 0;

			try
			{
				if ( value.StartsWith( "0x" ) )
					return Convert.ToInt32( value.Substring( 2 ), 16 );

				return Convert.ToInt32( value );
			}
			catch
			{
				return 0;
			}
		}
	}
}
