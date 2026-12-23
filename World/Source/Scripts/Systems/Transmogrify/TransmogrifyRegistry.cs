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
	//
	// Each row also records the class of the item it was recorded for. Serials are
	// reused once a world is discarded and rebuilt, so a row whose class does not
	// match the item holding the serial now is a leftover from the old world: it is
	// ignored by every lookup (a fresh item can no longer inherit an old hidden,
	// renamed or tier flag) and dropped when the world loads.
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

			// The item was given the "Hidden" appearance: while it is worn its art
			// is the nodraw tile so the paperdoll and character sprite draw nothing.
			// The row's ItemID still holds the original art so Revert can restore it.
			public bool Hidden;

			// The art the item shows when it is not being worn (the appearance it
			// had when Hidden was chosen). Worn hidden items wear the nodraw tile;
			// carried, dragged and ground items wear this art so they remain normal
			// manipulable objects. 0 on rows that predate it (falls back to ItemID).
			public int ShownItemID;

			// The class the row was recorded for (item.GetType().FullName). Rows are
			// keyed by serial, and a discarded world's serials are handed out again, so
			// a row left behind by the old world could otherwise attach itself to a
			// brand-new item that lands on its serial - a fresh hood turning invisible
			// because an old row for that serial said Hidden. Empty on rows written by
			// builds before this was tracked; Load adopts those once with the class of
			// the item now holding the serial.
			public string TypeName;
		}

		private static readonly Dictionary<int, Original> m_Table = new Dictionary<int, Original>();

		// True when the row belongs to this item. A row recorded for a different
		// class is a leftover from the world that had an item on this serial before,
		// so none of its flags may be applied to the item holding the serial now.
		// Rows written before the class was tracked (TypeName empty) are trusted;
		// Load adopts those with their item's class.
		private static bool RowBelongsTo( Item item, Original original )
		{
			if ( item == null || item.Deleted || original == null )
				return false;

			if ( string.IsNullOrEmpty( original.TypeName ) )
				return true;

			return string.Equals( original.TypeName, item.GetType().FullName, StringComparison.Ordinal );
		}

		// The row recorded for this item, or false when there is none - including
		// when the row at its serial belongs to a different class (RowBelongsTo).
		private static bool TryGetRow( Item item, out Original original )
		{
			original = null;

			if ( item == null || item.Deleted )
				return false;

			Original stored;

			if ( !m_Table.TryGetValue( item.Serial.Value, out stored ) )
				return false;

			if ( !RowBelongsTo( item, stored ) )
				return false;

			original = stored;

			return true;
		}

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
			Original original;

			return TryGetRow( item, out original );
		}

		// Looks up the art the item had when its baseline was recorded. False when
		// nothing is recorded, so the caller keeps the item's current appearance.
		public static bool TryGetOriginal( Item item, out int itemID )
		{
			itemID = 0;

			if ( item == null )
				return false;

			Original original;

			if ( !TryGetRow( item, out original ) )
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

			if ( !TryGetRow( item, out original ) || ( !original.HasName && !original.HasCaption ) )
				return false;

			name = original.HasCaption ? original.Caption : original.Name;

			return true;
		}

		// True when the item currently carries a name the player set (through the
		// transmog picker, the engraving tools, the branding iron or a temporary
		// enchant). Arty.setArtifact consults this on every lift of a gift artefact,
		// because its template-name repair would otherwise undo the rename the
		// moment the item is moved. The flag is stored with the row, upgraded for
		// rows written by older builds in Load, and persisted as soon as it changes.
		public static bool IsRenamed( Item item )
		{
			if ( item == null || item.Deleted )
				return false;

			Original original;

			return TryGetRow( item, out original ) && original.Renamed;
		}

		// Records whether the item's current name was authored by the player.
		// Apply calls it before writing the new name, so a missing row still
		// captures the pre-rename name; Revert clears it when it puts the recorded
		// name back. A change is written to Originals.xml straight away so a crash
		// cannot lose a rename the player just made (Save never prunes).
		public static void SetRenamed( Item item, bool renamed )
		{
			if ( item == null || item.Deleted )
				return;

			Original original;

			if ( !TryGetRow( item, out original ) )
			{
				if ( !renamed )
					return; // nothing stored, nothing to flag

				Remember( item );

				if ( !TryGetRow( item, out original ) )
					return;
			}

			if ( original.Renamed == renamed )
				return;

			original.Renamed = renamed;

			SaveQuietly( "saving the rename flag failed" );
		}

		// Applies a rename a player made outside the transmog picker (the weapon
		// renaming tool, the legendary branding iron). Mirrors the picker's Apply
		// path: a typed name is recorded as a player rename so Arty.setArtifact
		// leaves it alone, a non-blank authored ColorText1 caption is cleared so
		// the Name line is what the tooltip shows, and the name is written. Blank
		// or whitespace removes the custom name and clears the flag again.
		public static void ApplyPlayerRename( Item item, string name )
		{
			if ( item == null || item.Deleted )
				return;

			bool blank = string.IsNullOrEmpty( name ) || name.Trim().Length == 0;
			bool custom = !blank && name != item.DefaultName;

			// Record the flag before the name/caption change so a row created here
			// captures the pre-rename values.
			SetRenamed( item, custom );

			if ( !string.IsNullOrEmpty( item.ColorText1 ) && item.ColorText1.Trim().Length > 0 )
				item.ColorText1 = null;

			item.Name = custom ? name : null;
		}

		// Puts back the name and caption an item had before a temporary effect
		// (the enchant spells) wrote over them. `implicitName` means the saved
		// text was only a SyncName fallback rather than a name the item owned.
		// The name is restored either way; the rename flag is only left set when
		// the restored name is genuinely player-chosen - not the class template,
		// the item's DefaultName or the art label - so ending an enchant never
		// flags a template-named item as renamed, and never drops a real one.
		public static void RestoreTemporaryName( Item item, string name, bool implicitName, string caption )
		{
			if ( item == null || item.Deleted )
				return;

			item.Name = string.IsNullOrEmpty( name ) ? null : name;

			if ( !string.IsNullOrEmpty( caption ) )
				item.ColorText1 = caption;

			// After the name/caption are back, so a row created here captures the
			// restored values rather than the temporary "[enchanted]" ones.
			SetRenamed( item, !implicitName && IsPlayerChosenName( item, name ) );
		}

		// True when `name` is a name a player chose rather than the class template
		// (what a fresh instance of the class is called) or the base art label.
		// Classes like the Level* artefacts have no template name at all, so the
		// art label is the only default they have.
		private static bool IsPlayerChosenName( Item item, string name )
		{
			if ( item == null || string.IsNullOrEmpty( name ) )
				return false;

			if ( string.Equals( name, item.DefaultName, StringComparison.Ordinal ) )
				return false;

			string template = TemplateName( item.GetType(), new Dictionary<Type, string>() );

			if ( !string.IsNullOrEmpty( template ) && string.Equals( name, template, StringComparison.Ordinal ) )
				return false;

			return !IsArtLabel( item, name );
		}

		// Compares against the raw tiledata label (what SyncName writes) and the
		// picker's title-cased base label.
		private static bool IsArtLabel( Item item, string name )
		{
			if ( item == null || string.IsNullOrEmpty( name ) || item.ItemID <= 0 )
				return false;

			string raw = TileData.ItemTable[item.ItemID & TileData.MaxItemValue].Name;

			if ( !string.IsNullOrEmpty( raw ) && string.Equals( name, raw, StringComparison.Ordinal ) )
				return true;

			string label = TransmogrifyCatalog.BaseName( item );

			return !string.IsNullOrEmpty( label ) && string.Equals( name, label, StringComparison.Ordinal );
		}

		// Creates the record for an item whose row was lost while its renamed Name
		// survived (the old prune-at-save path could empty the file before this
		// build). The name the class template would use is planted as the original,
		// so a lift keeps the player's name and Revert can still put the artefact's
		// own name back. `nameIsDefault` marks a class that has no template name
		// (the Level* artefacts), whose original is the art label and stays implicit.
		// False when a row already exists.
		public static bool RecoverRename( Item item, string originalName, bool nameIsDefault = false )
		{
			if ( item == null || item.Deleted || string.IsNullOrEmpty( originalName ) )
				return false;

			int serial = item.Serial.Value;

			Original existing;

			// A row recorded for a different class is a leftover at this serial, not
			// a record for this item: the recovery replaces it.
			if ( m_Table.TryGetValue( serial, out existing ) && RowBelongsTo( item, existing ) )
				return false;

			Original original = new Original();

			original.ItemID = item.ItemID;
			original.Hue = item.Hue;
			original.TypeName = item.GetType().FullName;
			original.HasName = true;
			original.Name = originalName;
			original.NameIsDefault = nameIsDefault;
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
		// the Renamed flag existed and rows that still carry a stale
		// renamed="false": any such rename must survive a lift. A name SyncName
		// just filled in from tiledata/cliloc (NameWasSynced) is not a player
		// rename, so it is not treated as one.
		private static bool NameDiffersFromRecord( Item item, Original original )
		{
			if ( item == null || item.Deleted || item.NameWasSynced )
				return false;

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

			return TryGetRow( item, out original ) && original.TierHidden;
		}

		// Turns the loot tier display off (or back on) for one item. The flag rides on
		// the same row as the original appearance record, so it saves with it - no
		// extra file and no core change.
		public static void SetTierHidden( Item item, bool hidden )
		{
			if ( item == null || item.Deleted )
				return;

			Original original;

			if ( !TryGetRow( item, out original ) )
			{
				if ( !hidden )
					return; // nothing stored, nothing to turn back on

				// Remember captures the current art, which is the right baseline for a
				// later Revert as well.
				Remember( item );

				if ( !TryGetRow( item, out original ) )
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

		// True when the item's appearance was set to the Hidden look.
		// The art itself lives in ItemID while worn; this flag records the choice so
		// the hover notice, the equip refusal and Revert all see it.
		public static bool IsHidden( Item item )
		{
			if ( item == null || item.Deleted )
				return false;

			Original original;

			return TryGetRow( item, out original ) && original.Hidden;
		}

		// The art the item shows when it is not worn: its current visible art, or
		// GraphicID when the clothing-mod system has swapped ItemID for a placeholder.
		private static int VisibleArt( Item item )
		{
			if ( item == null )
				return 0;

			int art = item.ItemID;

			if ( TransmogrifyCatalog.IsHiddenArt( art ) || Item.isModded( item ) )
				art = item.GraphicID;

			if ( TransmogrifyCatalog.IsHiddenArt( art ) )
				art = item.ItemID;

			return art;
		}

		// Keeps the item's art in step with whether it is actually being worn: a
		// hidden item is blank on the mobile (paperdoll and character sprite) and
		// its normal art everywhere else, so it stays a visible manipulable object
		// and the client still recognises it as wearable when dragged back on.
		// Called from equip/unequip hooks and at load; only swaps art when needed.
		// forceShown is used when an item comes off a mobile (unequip/lift): the
		// stored visible art always wins there, even if another lift hook (such as
		// Arty.setArtifact) has just rewritten ItemID.
		public static void SyncAppearance( Item item )
		{
			SyncAppearance( item, false );
		}

		public static void SyncAppearance( Item item, bool forceShown )
		{
			if ( item == null || item.Deleted )
				return;

			Original original;

			if ( !TryGetRow( item, out original ) || !original.Hidden )
				return;

			bool changed = false;

			if ( item.Parent is Mobile )
			{
				if ( item.ItemID != TransmogrifyCatalog.HiddenItemID )
				{
					TransmogrifyTool.SetAppearance( item, TransmogrifyCatalog.HiddenItemID );
					changed = true;
				}
			}
			else
			{
				int shown = original.ShownItemID > 0 ? original.ShownItemID : original.ItemID;

				if ( shown > 0 && ( forceShown || TransmogrifyCatalog.IsHiddenArt( item.ItemID ) ) )
				{
					if ( item.ItemID != shown )
					{
						TransmogrifyTool.SetAppearance( item, shown );
						changed = true;
					}
				}
			}

			if ( changed )
				RefreshWearer( item );
		}

		// Re-runs the shard's clothing-mod layer pass for the mobile wearing the
		// item. When an outer garment (robe, coat, shroud) is hidden or shown the
		// layers it covers must be recalculated: hiding the robe reveals (undoMod)
		// the armour underneath, and making it visible again hides the covered
		// layers as normal wear would.
		private static void RefreshWearer( Item item )
		{
			if ( item == null || item.Deleted )
				return;

			Mobile wearer = item.Parent as Mobile;

			if ( wearer != null && !wearer.Deleted )
				wearer.ProcessClothing();
		}

		// Records (or clears) the Hidden appearance on the item's row and saves at
		// once, like the loot-tier switch, so the state survives a crash. Choosing
		// Hidden stores the current visible art so the item keeps looking normal
		// whenever it is not worn; clearing puts that art back if it was nodraw.
		public static void SetHidden( Item item, bool hidden )
		{
			if ( item == null || item.Deleted )
				return;

			Original original;

			if ( !TryGetRow( item, out original ) )
			{
				if ( !hidden )
					return; // nothing stored, nothing to clear

				Remember( item );

				if ( !TryGetRow( item, out original ) )
					return;
			}

			if ( original.Hidden == hidden )
			{
				SyncAppearance( item );
				RefreshWearer( item );
				return;
			}

			if ( hidden )
			{
				int shown = VisibleArt( item );

				if ( shown <= 0 || TransmogrifyCatalog.IsHiddenArt( shown ) )
					shown = original.ShownItemID > 0 ? original.ShownItemID : original.ItemID;

				original.ShownItemID = shown;
				original.Hidden = true;

				SaveQuietly( "saving the hidden appearance flag failed" );
				SyncAppearance( item );
				RefreshWearer( item );
			}
			else
			{
				int shown = original.ShownItemID > 0 ? original.ShownItemID : original.ItemID;

				original.Hidden = false;
				original.ShownItemID = 0;

				if ( TransmogrifyCatalog.IsHiddenArt( item.ItemID ) && shown > 0 )
					TransmogrifyTool.SetAppearance( item, shown );

				SaveQuietly( "saving the hidden appearance flag failed" );
				RefreshWearer( item );
			}
		}

		// System notice shown when a hidden item is lifted: the player sees an empty
		// paperdoll cell or bag slot, so lifting it explains why it looked blank.
		// Returns true when the notice was sent.
		public static bool NotifyLifted( Mobile from, Item item )
		{
			if ( from == null || from.Deleted || item == null || item.Deleted )
				return false;

			if ( !IsHidden( item ) )
				return false;

			from.SendMessage( "This item has had its appearance hidden." );

			return true;
		}

		// Called when an equip attempt has already failed only because this slot is
		// still occupied. If the piece in the slot is hidden the player cannot see
		// why it will not fit, so tell them how to remove it from the paperdoll.
		// Returns true when the notice was sent.
		public static bool NotifyEquipBlocked( Mobile from, Item item )
		{
			if ( from == null || from.Deleted || item == null || item.Deleted )
				return false;

			if ( item.Layer == Layer.Invalid )
				return false;

			Item worn = from.FindItemOnLayer( item.Layer );

			if ( worn == null || worn == item || !IsHidden( worn ) )
				return false;

			from.SendMessage( "You are wearing a hidden item in that slot, click and drag the proper cell next to your paperdoll in order to remove it first." );

			return true;
		}

		// Records the item's current visuals as its original - unless one is already
		// stored, because the first recorded look is the real original. Apply and the
		// first Revert both call this, whichever comes first.
		public static void Remember( Item item )
		{
			if ( item == null || item.Deleted )
				return;

			int serial = item.Serial.Value;

			Original existing;

			// The first recorded look is the real original, so an existing row for
			// this item is kept. A row recorded for a different class is a leftover
			// from the world that held this serial before; this item's own baseline
			// replaces it.
			if ( m_Table.TryGetValue( serial, out existing ) && RowBelongsTo( item, existing ) )
				return;

			Original original = new Original();

			original.ItemID = item.ItemID;
			original.Hue = item.Hue;
			original.TypeName = item.GetType().FullName;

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

			if ( TryGetRow( item, out original ) )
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

			Original original;

			if ( !TryGetRow( item, out original ) )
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
				item.Name = original.NameIsDefault ? null : original.Name;

			// Put an authored caption back too; the rename cleared it so the Name
			// line would be the visible one.
			if ( original.HasCaption )
				item.ColorText1 = string.IsNullOrEmpty( original.Caption ) ? null : original.Caption;

			// The recorded name is back (or, on an older row without one, the
			// rename is no longer in force), and the original art is no longer
			// hidden, so clear both flags and persist the revert at once rather
			// than waiting for the next world save.
			bool dirty = false;

			if ( original.Renamed )
			{
				original.Renamed = false;
				dirty = true;
			}

			if ( original.Hidden )
			{
				original.Hidden = false;
				original.ShownItemID = 0;
				dirty = true;
			}

			if ( dirty )
				SaveQuietly( "saving the revert failed" );

			RefreshWearer( item );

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
			string path = FilePath;

			if ( !File.Exists( path ) )
				return;

			// Parse into a fresh table and swap it in only once the whole file has
			// been read. A corrupt or partial Originals.xml throws inside the try
			// and returns here, so it can never clear the rows the shard already
			// holds in memory. Save() stays never-prune; stale rows drop here.
			Dictionary<int, Original> table = new Dictionary<int, Original>();

			int dropped = 0;

			try
			{
				XmlDocument doc = new XmlDocument();
				doc.Load( path );

				XmlElement root = doc["transmogrify"];

				if ( root == null )
				{
					Console.WriteLine( "[Transmogrify] Saves/Transmogrify/Originals.xml has no <transmogrify> root; keeping {0} record(s) already in memory.", m_Table.Count );
					return;
				}

				foreach ( XmlElement node in root.GetElementsByTagName( "item" ) )
				{
					int serial = ParseInt( node.GetAttribute( "serial" ) );
					int itemID = ParseInt( node.GetAttribute( "id" ) );
					int hue = ParseInt( node.GetAttribute( "hue" ) );
					string type = node.GetAttribute( "type" );

					if ( serial == 0 || itemID <= 0 )
						continue;

					// the item may have been deleted since the file was written
					Item item = World.FindItem( (Serial) serial );

					if ( item == null )
					{
						dropped++;
						continue;
					}

					// A row written for a different class is a leftover from the world
					// that had an item on this serial before: serials are handed out
					// again, so the item here now is not the one the row describes.
					// Applying it would e.g. hide a brand-new hood because an old row
					// for that serial said Hidden. Drop it like any other stale row.
					if ( !string.IsNullOrEmpty( type ) && !string.Equals( type, item.GetType().FullName, StringComparison.Ordinal ) )
					{
						dropped++;
						continue;
					}

					Original original = new Original();

					original.ItemID = itemID;
					original.Hue = hue;

					// Rows written before the class was tracked are adopted with the
					// class of the item now holding the serial (RowBelongsTo trusts
					// them, and from this load on they are checked like any other row).
					original.TypeName = string.IsNullOrEmpty( type ) ? item.GetType().FullName : type;

					original.TierHidden = IsTrue( node.GetAttribute( "tier" ) );
					original.Hidden = IsTrue( node.GetAttribute( "hidden" ) );

					string shown = node.GetAttribute( "shown" );

					if ( !string.IsNullOrEmpty( shown ) )
						original.ShownItemID = ParseInt( shown );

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

					// The rename flag is upgraded, not just read: a stale
					// renamed="false" (or a file from a build with no attribute) is
					// overridden when the item's visible name no longer matches the
					// recorded original - the player renamed it outside the picker
					// after the row was written, and a lift must not undo it.
					bool differs = NameDiffersFromRecord( item, original );

					if ( node.HasAttribute( "renamed" ) )
						original.Renamed = IsTrue( node.GetAttribute( "renamed" ) ) || differs;
					else
						original.Renamed = differs;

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

					table[serial] = original;
				}
			}
			catch ( Exception ex )
			{
				Console.WriteLine( "[Transmogrify] loading Saves/Transmogrify/Originals.xml failed: {0}", ex );
				return;
			}

			m_Table.Clear();

			foreach ( KeyValuePair<int, Original> kv in table )
				m_Table[kv.Key] = kv.Value;

			// Put every hidden item's art back in step with where it is now: worn
			// ones stay blank, everything else regains its visible art (this also
			// repairs items saved nodraw in a pack by the first Hidden build).
			foreach ( KeyValuePair<int, Original> kv in m_Table )
			{
				if ( !kv.Value.Hidden )
					continue;

				try
				{
					Item hidden = World.FindItem( (Serial) kv.Key );

					SyncAppearance( hidden );
					RefreshWearer( hidden );
				}
				catch ( Exception ex )
				{
					Console.WriteLine( "[Transmogrify] syncing a hidden item on load failed: {0}", ex );
				}
			}

			Console.WriteLine( "[Transmogrify] {0} original appearance(s) loaded from Saves/Transmogrify/Originals.xml{1}.",
				m_Table.Count, dropped > 0 ? " (" + dropped + " stale row(s) dropped)" : "" );
		}

		// Repairs records lost by older builds. Any artefact (gift or not: the
		// Level* items and hand-made artefacts such as Mangar's robes count too)
		// whose saved name no longer matches the name its class gives a fresh
		// instance was renamed by a player (transmog, an engraving tool, an
		// appearance tool allowed by S_ChangeArtyLook) while its row was missing:
		// plant the template name as the original and mark it renamed, so the lift
		// repair leaves the name alone and Revert still knows what to restore.
		//
		// Classes with no template name (the Level* artefacts) fall back to their
		// default/art label, which is recorded as an implicit original.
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

				if ( item == null || item.Deleted || item.ArtifactLevel <= ArtifactLevel.None )
					continue;

				Original existing;

				if ( string.IsNullOrEmpty( item.Name ) || item.NameWasSynced || TryGetRow( item, out existing ) )
					continue;

				string template = TemplateName( item.GetType(), templates );
				bool nameIsDefault = false;

				if ( string.IsNullOrEmpty( template ) )
				{
					template = item.DefaultName;

					if ( string.IsNullOrEmpty( template ) )
						template = TransmogrifyCatalog.BaseName( item );

					nameIsDefault = true;
				}

				if ( string.IsNullOrEmpty( template ) || string.Equals( item.Name, template, StringComparison.Ordinal ) )
					continue;

				if ( RecoverRename( item, template, nameIsDefault ) )
					recovered++;
			}

			if ( recovered == 0 )
				return;

			Console.WriteLine( "[Transmogrify] recovered {0} renamed artefact{1} whose record was missing.", recovered, recovered == 1 ? "" : "s" );

			SaveQuietly( "saving recovered renames failed" );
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

		// Save() with its exception swallowed and logged; used where a persistence
		// failure must never break the action that triggered it (a rename, a
		// revert, a recovered row). Save() itself keeps the temp-file swap.
		private static void SaveQuietly( string what )
		{
			try
			{
				Save();
			}
			catch ( Exception ex )
			{
				Console.WriteLine( "[Transmogrify] {0}: {1}", what, ex );
			}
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

					// The class the row was recorded for, so Load can tell a live row
					// from a leftover whose serial now belongs to a different item.
					// Rows written by older builds carry no type and are adopted on load.
					if ( !string.IsNullOrEmpty( kv.Value.TypeName ) )
						xml.WriteAttributeString( "type", kv.Value.TypeName );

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

					// only written when the item wears the Hidden appearance, so the
					// file stays exactly as it was for everything else
					if ( kv.Value.Hidden )
					{
						xml.WriteAttributeString( "hidden", "true" );

						if ( kv.Value.ShownItemID > 0 )
							xml.WriteAttributeString( "shown", "0x" + kv.Value.ShownItemID.ToString( "X4" ) );
					}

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
