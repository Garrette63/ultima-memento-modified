using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Server;

namespace Server.Items
{
	// One selectable appearance: the art, the name we show the player, and the
	// base item that art comes from.
	public class TransmogrifyOption
	{
		public int ItemID;
		public int Hue;
		public string Name;
		public string Source;
		public Layer Layer;

		// What the art actually belongs to. A single art can be shared by several
		// classes, so these flags are merged rather than trusting the first class found.
		public bool IsShield;
		public bool IsWeapon;
		public bool IsArmor;
		public bool IsClothing;
		public bool IsTrinket;

		// The sounds the art makes when a swing lands or misses. A weapon's voice
		// lives on its class (DefHitSound/DefMissSound), so it is captured from the
		// weapon that supplies the appearance and carried onto whatever is reshaped
		// into it - a whip turned into a club must thud, not crack. HasSounds stays
		// false for art that is not a weapon and has no strike sound of its own.
		public int HitSound;
		public int MissSound;
		public bool HasSounds;

		// Weapon arts can be shared too; every weapon skill that can use this art is
		// kept, so a weapon may only be reshaped into another weapon of its own skill.
		public List<SkillName> WeaponSkills;

		public TransmogrifyOption( int itemID, int hue, string name, string source, Layer layer, Type sourceType, bool hasWeaponSkill, SkillName weaponSkill, int hitSound, int missSound )
		{
			ItemID = itemID;
			Hue = hue;
			Name = name;
			Source = source;
			Layer = layer;
			WeaponSkills = new List<SkillName>();

			AddSource( sourceType, hasWeaponSkill, weaponSkill, hitSound, missSound );
		}

		public void AddSource( Type sourceType, bool hasWeaponSkill, SkillName weaponSkill, int hitSound, int missSound )
		{
			if ( sourceType == null )
				return;

			if ( typeof( BaseShield ).IsAssignableFrom( sourceType ) )
				IsShield = true;

			if ( typeof( BaseArmor ).IsAssignableFrom( sourceType ) )
				IsArmor = true;

			if ( typeof( BaseClothing ).IsAssignableFrom( sourceType ) )
				IsClothing = true;

			if ( typeof( BaseTrinket ).IsAssignableFrom( sourceType ) )
				IsTrinket = true;

			if ( typeof( BaseWeapon ).IsAssignableFrom( sourceType ) )
			{
				IsWeapon = true;

				if ( hasWeaponSkill && !WeaponSkills.Contains( weaponSkill ) )
					WeaponSkills.Add( weaponSkill );

				// The first class that supplies this art also supplies its voice.
				// Art is visual: when two classes share one, the sounds they make
				// are normally the same pair anyway.
				if ( !HasSounds )
				{
					HitSound = hitSound;
					MissSound = missSound;
					HasSounds = true;
				}
			}
		}

		public bool UsesWeaponSkill( SkillName skill )
		{
			return WeaponSkills.Contains( skill );
		}
	}

	// Extra appearances a class wants the catalogue to know even though its
	// parameterless constructor only rolls them on some runs - a branch that
	// only fires part of the time (WizardWand's one-in-ten scepter roll) would
	// otherwise leave the other branch's art missing until a restart rolled it.
	// Applied to the class:
	//   [TransmogrifyVariants( 0xDF2, 0xDF3, 0xDF4, 0xDF5, 0x26BC, 0x26C6 )]
	// Each art is registered under the class's own slot, family, weapon skill
	// and voice, exactly like an art the constructor rolled.
	[AttributeUsage( AttributeTargets.Class, AllowMultiple = false )]
	public class TransmogrifyVariantsAttribute : Attribute
	{
		private readonly int[] m_ItemIDs;

		public int[] ItemIDs { get { return m_ItemIDs; } }

		public TransmogrifyVariantsAttribute( params int[] itemIDs )
		{
			m_ItemIDs = itemIDs ?? new int[0];
		}
	}

	// Builds (once) a table of every wearable appearance in the shard, grouped by
	// the equipment slot it occupies. "Wearable" is decided by Item.Layer, which
	// this shard derives from the art's tiledata, so containers/spawners/etc. fall
	// out automatically (their Layer is Invalid).
	public static class TransmogrifyCatalog
	{
		private static Dictionary<Layer, List<TransmogrifyOption>> m_Table;
		private static readonly object m_Sync = new object();

		public static List<TransmogrifyOption> OptionsFor( Layer layer )
		{
			Ensure();

			List<TransmogrifyOption> list;

			if ( m_Table != null && m_Table.TryGetValue( layer, out list ) )
				return list;

			return new List<TransmogrifyOption>();
		}

		public static int CountFor( Layer layer )
		{
			return OptionsFor( layer ).Count;
		}

		// Legacy nodraw tile used by earlier Hidden builds. It is still recognised
		// when loading old saved items, but the picker now shows HiddenItemID.
		public const int NodrawItemID = 0x1;

		// The blank "unused" art a hidden item carries everywhere: while worn, while
		// dragged off the paperdoll, and as the tile shown for the Hidden option in
		// the picker. Graphic 0 is blank in the client and, unlike 0x1, does not
		// trip the client's robe coverage rule (Mobile.IsCovered culls Torso/Arms
		// whenever a non-zero graphic sits on the Robe layer), so armour and sleeves
		// under a hidden robe stay visible.
		public const int HiddenItemID = 0x0;
		public const string HiddenName = "Hidden";

		public static bool IsHiddenArt( int itemID )
		{
			return itemID == HiddenItemID || itemID == NodrawItemID;
		}

		// Weapons, shields and anything else held in the hands can never be hidden:
		// the hand slots are the one place the client cannot draw a layer-less
		// "empty" cell the player can still drag from, so the option is not offered.
		public static bool CanHide( Item source )
		{
			if ( source == null || source.Deleted )
				return false;

			if ( !CanReshape( source ) )
				return false;

			if ( source is BaseWeapon || source is BaseShield )
				return false;

			Layer layer = source.Layer;

			if ( layer == Layer.OneHanded || layer == Layer.TwoHanded )
				return false;

			return IsWearable( layer );
		}

		public static bool IsHiddenAppearance( TransmogrifyOption option )
		{
			return option != null && option.ItemID == HiddenItemID;
		}

		// The filtered list for a particular item. Layer alone is not enough for the
		// hand slots: shields, two-handed weapons, torches and lanterns all share
		// Layer.TwoHanded, and pugilist gloves share Layer.Gloves with ordinary
		// gloves. A shield may only become another shield; a weapon may only become
		// another weapon that uses the same weapon skill; other hand-slot equipment
		// stays within its own family, and every non-hand item gets a Hidden option last.
		public static List<TransmogrifyOption> OptionsFor( Item source )
		{
			if ( source == null || source.Deleted )
				return new List<TransmogrifyOption>();

			List<TransmogrifyOption> all = OptionsFor( source.Layer );
			List<TransmogrifyOption> filtered = new List<TransmogrifyOption>();

			if ( source is BaseShield )
			{
				for ( int i = 0; i < all.Count; i++ )
				{
					if ( all[i].IsShield )
						filtered.Add( all[i] );
				}

				return filtered;
			}

			if ( source is BaseWeapon )
			{
				SkillName skill = ( (BaseWeapon) source ).Skill;

				for ( int i = 0; i < all.Count; i++ )
				{
					if ( all[i].IsWeapon && all[i].UsesWeaponSkill( skill ) )
						filtered.Add( all[i] );
				}

				return filtered;
			}

			if ( !IsHandSlot( source.Layer ) )
			{
				filtered.AddRange( all );
				AddHiddenOption( filtered, source );
				return filtered;
			}

			bool clothing = source is BaseClothing;
			bool trinket = source is BaseTrinket;
			bool armor = source is BaseArmor;

			// A hand-slot item that is not one of the known families (a tool or a
			// light, for example) gets no options rather than being mixed with weapons.
			if ( !clothing && !trinket && !armor )
				return filtered;

			for ( int i = 0; i < all.Count; i++ )
			{
				if ( clothing && !all[i].IsClothing )
					continue;

				if ( trinket && !all[i].IsTrinket )
					continue;

				if ( armor && ( !all[i].IsArmor || all[i].IsShield ) )
					continue;

				filtered.Add( all[i] );
			}

			AddHiddenOption( filtered, source );

			return filtered;
		}

		// "Hidden" is always the last option offered for any reshapable item that
		// is not held in the hands. It is created per call rather than added to the
		// cached per-slot catalogue, which stays purely item appearances.
		private static void AddHiddenOption( List<TransmogrifyOption> list, Item source )
		{
			if ( list == null || !CanHide( source ) )
				return;

			list.Add( new TransmogrifyOption( HiddenItemID, 0, HiddenName, "hidden", source.Layer, source.GetType(), false, SkillName.Swords, 0, 0 ) );
		}

		public static int CountFor( Item source )
		{
			return OptionsFor( source ).Count;
		}

		// What the transmogrifier will accept as a target. Shields are armor and are
		// therefore covered by BaseArmor; weapons are now accepted too, but their
		// options are restricted to weapons of the same skill above. Trinkets whose
		// art is really clothing or jewellery - sashes, belts, loincloths, circlets
		// and necklaces - sit on ordinary equipment slots and are accepted as well;
		// the trinket slot itself and hand-held trinkets stay out.
		public static bool CanReshape( Item item )
		{
			if ( item == null || item.Deleted )
				return false;

			if ( item is BaseArmor || item is BaseClothing || item is BaseWeapon )
				return true;

			return item is BaseTrinket && IsReshapableTrinketLayer( item.Layer );
		}

		// The non-trinket slots that clothing and jewellery trinkets occupy. Each
		// of these already has ordinary armour or clothing appearances in the
		// catalogue, so the trinket can be reshaped into looks for its own slot.
		private static bool IsReshapableTrinketLayer( Layer layer )
		{
			switch ( layer )
			{
				case Layer.Helm:
				case Layer.Neck:
				case Layer.Waist:
				case Layer.MiddleTorso:
					return true;
			}

			return false;
		}

		private static bool IsHandSlot( Layer layer )
		{
			return layer == Layer.OneHanded || layer == Layer.TwoHanded || layer == Layer.Gloves;
		}

		// Diagnostics: total appearances known across every slot.
		public static int TotalCount
		{
			get
			{
				Ensure();

				int total = 0;

				if ( m_Table != null )
				{
					foreach ( List<TransmogrifyOption> list in m_Table.Values )
						total += list.Count;
				}

				return total;
			}
		}

		public static int SlotCount
		{
			get
			{
				Ensure();

				return m_Table == null ? 0 : m_Table.Count;
			}
		}

		// Lets a GM regenerate the table after new items are added (scripted or live).
		public static void Rebuild()
		{
			lock ( m_Sync )
			{
				m_Table = null;
			}

			Ensure();
		}

		private static void Ensure()
		{
			if ( m_Table != null )
				return;

			lock ( m_Sync )
			{
				if ( m_Table != null )
					return;

				m_Table = Build();
			}
		}

		private static Dictionary<Layer, List<TransmogrifyOption>> Build()
		{
			Dictionary<Layer, List<TransmogrifyOption>> table = new Dictionary<Layer, List<TransmogrifyOption>>();
			Dictionary<string, TransmogrifyOption> seen = new Dictionary<string, TransmogrifyOption>();

			// Item types live in the script assemblies, not in the core assembly that
			// defines Server.Item, so scan the core plus every loaded script assembly
			// (the same set GenCategorization uses).
			List<Assembly> assemblies = new List<Assembly>();

			AddAssembly( assemblies, Server.Core.Assembly );
			AddAssembly( assemblies, typeof( TransmogrifyCatalog ).Assembly );

			if ( Server.ScriptCompiler.Assemblies != null )
			{
				for ( int i = 0; i < Server.ScriptCompiler.Assemblies.Length; i++ )
					AddAssembly( assemblies, Server.ScriptCompiler.Assemblies[i] );
			}

			for ( int a = 0; a < assemblies.Count; a++ )
			{
				Type[] types = SafeTypes( assemblies[a] );

			for ( int i = 0; i < types.Length; i++ )
			{
				Type t = types[i];

				if ( t == null || !t.IsClass || t.IsAbstract || t.IsGenericTypeDefinition )
					continue;

				// In this shard [Constructable] marks the parameterless constructor,
				// not the type (this is the same test GenCategorization uses).
				ConstructorInfo ctor = t.GetConstructor( Type.EmptyTypes );

				if ( ctor == null || !ctor.IsDefined( typeof( ConstructableAttribute ), false ) )
					continue;

				// Only the wearable families. Everything else (containers, spawners,
				// decorations, ...) cannot fill a slot anyway, and this keeps the scan
				// from running arbitrary item constructors that populate contents.
				if ( !IsWearableFamily( t ) )
					continue;

				// Redundant classes that must not supply appearances. LevelElvenPants
				// now wears the long-pants art family, which the real LongPants /
				// GiftLongPants / LevelLongPants classes already offer.
				if ( IsExcludedSource( t ) )
					continue;

				Item made = null;
				List<int[]> rolled = new List<int[]>();

				try
				{
					// Item classes that randomise their art in the constructor
					// (ItemID = Utility.RandomList( ... )) only reveal one of
					// their shapes per instance - and a different one on every
					// server start - so the roll is listened to (thread-static
					// listener; cleared again below) and the list registered
					// after the instance is built.
					Utility.RandomListListener = delegate( int[] list )
					{
						if ( list != null )
							rolled.Add( list );
					};

					made = ctor.Invoke( null ) as Item;

					if ( made == null || made.Deleted || made.ItemID <= 0 )
						continue;

					Layer layer = made.Layer;

					if ( !IsWearable( layer ) )
						continue;

					// The trinket slot is never reshapable (CanReshape refuses
					// Layer.Trinket), so its items are not appearances a picker
					// can offer - and several of them (TrinketTalisman, for one)
					// roll their art at random, which would only make the
					// catalogue totals wobble from start to start.
					if ( layer == Layer.Trinket )
						continue;

					// Art deliberately kept out of the picker: the demon-wings cloak and
					// the technology laser swords.
					if ( IsExcludedAppearance( made.ItemID ) )
						continue;

					BaseWeapon weapon = made as BaseWeapon;
					SkillName weaponSkill = weapon != null ? weapon.Skill : SkillName.Swords;
					bool hasWeaponSkill = weapon != null;
					int hitSound = weapon != null ? weapon.HitSound : 0;
					int missSound = weapon != null ? weapon.MissSound : 0;

					Register( table, seen, layer, made.ItemID, DisplayName( made, t ), t, hasWeaponSkill, weaponSkill, hitSound, missSound );

					// The rest of the class's own art family, when the constructor
					// rolled its ItemID from a list instead of using one fixed art.
					RegisterRolledVariants( table, seen, rolled, layer, made.ItemID, t, hasWeaponSkill, weaponSkill, hitSound, missSound );

					// Any arts the class declares with [TransmogrifyVariants],
					// for branches a single construction does not always reach.
					RegisterDeclaredVariants( table, seen, t, layer, made.ItemID, hasWeaponSkill, weaponSkill, hitSound, missSound );

					// Gem jewellery shares one family of arts (a necklace, circlet,
					// ring, bracelet or earrings for every gem type), but every class
					// only constructs with the plain default gem. Add the rest of the
					// family here so a gorget can be reshaped into any necklace look
					// and a helmet into any circlet look.
					BaseTrinket trinket = made as BaseTrinket;

					if ( trinket != null && trinket.Catalog == Catalogs.Jewelry && IsGemJewelryLayer( layer ) )
						RegisterGemVariants( table, seen, layer, t );
				}
				catch
				{
					// Some item constructors are not parameterless or have side effects;
					// anything that misbehaves is simply not offered as an appearance.
				}
				finally
				{
					Utility.RandomListListener = null;

					if ( made != null && !made.Deleted )
						made.Delete();
				}
			}
			}

			foreach ( List<TransmogrifyOption> list in table.Values )
			{
				list.Sort( delegate( TransmogrifyOption a, TransmogrifyOption b )
				{
					int byName = string.Compare( a.Name, b.Name, StringComparison.OrdinalIgnoreCase );

					if ( byName != 0 )
						return byName;

					// Gem families share one base name ("Necklace", "Circlet"), so
					// break the tie on the art to keep the gem order stable.
					return a.ItemID.CompareTo( b.ItemID );
				} );
			}

			int total = 0;

			foreach ( List<TransmogrifyOption> list in table.Values )
				total += list.Count;

			Console.WriteLine( "[Transmogrify] appearance catalog: {0} entries across {1} slots, from {2} assembl{3}.",
				total, table.Count, assemblies.Count, assemblies.Count == 1 ? "y" : "ies" );

			return table;
		}

		// Adds one appearance to the table, or merges its family, weapon skill and
		// voice into the existing entry when another class already supplied the
		// same art for the same slot.
		private static void Register( Dictionary<Layer, List<TransmogrifyOption>> table, Dictionary<string, TransmogrifyOption> seen,
			Layer layer, int itemID, string name, Type sourceType, bool hasWeaponSkill, SkillName weaponSkill, int hitSound, int missSound )
		{
			string key = ( (int)layer ) + ":" + itemID;

			TransmogrifyOption existing;

			if ( seen.TryGetValue( key, out existing ) )
			{
				// The same art can come from a gift/artifact wrapper or from a
				// second class; merge its family, weapon skill and voice into the
				// entry already in the table.
				existing.AddSource( sourceType, hasWeaponSkill, weaponSkill, hitSound, missSound );
				return;
			}

			List<TransmogrifyOption> list;

			if ( !table.TryGetValue( layer, out list ) )
			{
				list = new List<TransmogrifyOption>();
				table[layer] = list;
			}

			TransmogrifyOption option = new TransmogrifyOption( itemID, 0, name, sourceType.Name, layer, sourceType, hasWeaponSkill, weaponSkill, hitSound, missSound );

			seen[key] = option;
			list.Add( option );
		}

		// Some classes pick their art from a list in the parameterless
		// constructor (ItemID = Utility.RandomList( ... )): a single instance only
		// shows the one variant it rolled, and that roll changes on every server
		// start, which is why plate arms shapes, club shapes and others kept
		// disappearing from the picker again. While the class was constructed the
		// catalogue listened to Utility.RandomList; a rolled list that contains
		// the art the instance ended up with is that class's own art family, so
		// every usable entry in it is registered here under the same slot, weapon
		// skill and voice as the rolled art. The contains test matters: helpers a
		// constructor calls can roll lists of their own (skill ids, hues) which
		// must not be mistaken for art.
		private static void RegisterRolledVariants( Dictionary<Layer, List<TransmogrifyOption>> table, Dictionary<string, TransmogrifyOption> seen,
			List<int[]> rolled, Layer layer, int itemID, Type sourceType, bool hasWeaponSkill, SkillName weaponSkill, int hitSound, int missSound )
		{
			if ( rolled == null )
				return;

			for ( int i = 0; i < rolled.Count; i++ )
			{
				int[] list = rolled[i];

				if ( !ContainsArt( list, itemID ) )
					continue;

				for ( int j = 0; j < list.Length; j++ )
					RegisterVariantArt( table, seen, layer, list[j], itemID, sourceType, hasWeaponSkill, weaponSkill, hitSound, missSound );
			}
		}

		// Arts a class declares with [TransmogrifyVariants( ... )], so a branch
		// the one catalogue construction did not roll (WizardWand's scepters, or
		// its wands when the scepters were rolled) is still offered on every
		// start.
		private static void RegisterDeclaredVariants( Dictionary<Layer, List<TransmogrifyOption>> table, Dictionary<string, TransmogrifyOption> seen,
			Type sourceType, Layer layer, int itemID, bool hasWeaponSkill, SkillName weaponSkill, int hitSound, int missSound )
		{
			object[] attributes = sourceType.GetCustomAttributes( typeof( TransmogrifyVariantsAttribute ), false );

			for ( int a = 0; a < attributes.Length; a++ )
			{
				int[] arts = ( (TransmogrifyVariantsAttribute) attributes[a] ).ItemIDs;

				if ( arts == null )
					continue;

				for ( int i = 0; i < arts.Length; i++ )
					RegisterVariantArt( table, seen, layer, arts[i], itemID, sourceType, hasWeaponSkill, weaponSkill, hitSound, missSound );
			}
		}

		// One art from a class's own family. Non-zero, not the art already
		// registered as the rolled one, not excluded, and named by the tiledata
		// (an unnamed tile is not a shape a player can wear and would show as a
		// blank entry).
		private static void RegisterVariantArt( Dictionary<Layer, List<TransmogrifyOption>> table, Dictionary<string, TransmogrifyOption> seen,
			Layer layer, int art, int rolledItemID, Type sourceType, bool hasWeaponSkill, SkillName weaponSkill, int hitSound, int missSound )
		{
			if ( art <= 0 || art == rolledItemID || IsExcludedAppearance( art ) )
				return;

			string name = BaseName( art );

			if ( string.IsNullOrEmpty( name ) )
				return;

			Register( table, seen, layer, art, name, sourceType, hasWeaponSkill, weaponSkill, hitSound, missSound );
		}

		private static bool ContainsArt( int[] list, int itemID )
		{
			if ( list == null )
				return false;

			for ( int i = 0; i < list.Length; i++ )
			{
				if ( list[i] == itemID )
					return true;
			}

			return false;
		}

		// A constructed gem jewellery class only carries the default gem art, so
		// the catalogue would otherwise know just one necklace (or circlet, ring,
		// bracelet, earrings) shape per slot. The whole gem family is registered
		// here from the slot's gem art sequence.
		private static void RegisterGemVariants( Dictionary<Layer, List<TransmogrifyOption>> table, Dictionary<string, TransmogrifyOption> seen,
			Layer layer, Type sourceType )
		{
			for ( int g = (int)GemType.None; g <= (int)GemType.Pearl; g++ )
			{
				int art = BaseTrinket.GemItemID( layer, (GemType)g );

				if ( art <= 0 || IsExcludedAppearance( art ) )
					continue;

				// An art with no tiledata entry is not a shape a player could wear.
				string name = BaseName( art );

				if ( string.IsNullOrEmpty( name ) )
					continue;

				Register( table, seen, layer, art, name, sourceType, false, SkillName.Swords, 0, 0 );
			}
		}

		private static bool IsGemJewelryLayer( Layer layer )
		{
			switch ( layer )
			{
				case Layer.Helm:
				case Layer.Earrings:
				case Layer.Neck:
				case Layer.Bracelet:
				case Layer.Ring:
					return true;
			}

			return false;
		}

		private static void AddAssembly( List<Assembly> list, Assembly asm )
		{
			if ( asm == null )
				return;

			for ( int i = 0; i < list.Count; i++ )
			{
				if ( list[i] == asm )
					return;
			}

			list.Add( asm );
		}

		private static Type[] SafeTypes( Assembly asm )
		{
			try
			{
				return asm.GetTypes();
			}
			catch ( ReflectionTypeLoadException ex )
			{
				List<Type> ok = new List<Type>();

				if ( ex.Types != null )
				{
					for ( int i = 0; i < ex.Types.Length; i++ )
					{
						if ( ex.Types[i] != null )
							ok.Add( ex.Types[i] );
					}
				}

				return ok.ToArray();
			}
			catch
			{
				return new Type[0];
			}
		}

		private static bool IsWearableFamily( Type t )
		{
			return typeof( BaseArmor ).IsAssignableFrom( t )
				|| typeof( BaseClothing ).IsAssignableFrom( t )
				|| typeof( BaseWeapon ).IsAssignableFrom( t )
				|| typeof( BaseTrinket ).IsAssignableFrom( t );
		}

		// Classes that must never supply transmogrify appearances even though they
		// are wearable and constructable. LevelElvenPants shares the long-pants art
		// family with the real long-pants classes, so registering it would only add
		// redundant option sources. (Until #378 its art was the witch-hat shape,
		// which is what made a witch hat show up as a pants option.)
		private static bool IsExcludedSource( Type t )
		{
			return t == typeof( LevelElvenPants );
		}

		// Appearances that must never be offered as a transmogrify result. The demon
		// wings are a cloak art that reads as a creature part, and the laser swords
		// are technology weapons; both clash with the shard's normal equipment looks.
		// Filtering by art also covers the level/gift classes that reuse these shapes.
		private static bool IsExcludedAppearance( int itemID )
		{
			switch ( itemID )
			{
				case 0x2FC5: // demon wings
				case 0x317B: // demon wings (flipped)
				case 0x3FBA: // laser sword
				case 0x2CEB: // double laser sword
					return true;
			}

			return false;
		}

		private static bool IsWearable( Layer layer )
		{
			switch ( layer )
			{
				case Layer.Invalid:
				case Layer.Hair:
				case Layer.FacialHair:
				case Layer.Special:
				case Layer.Backpack:
				case Layer.Mount:
					return false;
			}

			return layer >= Layer.OneHanded && layer <= Layer.LastUserValid;
		}

		private static string DisplayName( Item item, Type t )
		{
			return BaseName( item );
		}

		// The player-facing name is the name of the *base* item - the art - never
		// the class, the artifact or the gift wrapper that happens to use it. An
		// artifact gorget therefore reads "Leather Gorget" and a stuffed one
		// "Stuffed Gorget", which is how the shard's tiledata names them.
		public static string BaseName( Item item )
		{
			if ( item == null )
				return "";

			string art = BaseName( item.ItemID );

			if ( !string.IsNullOrEmpty( art ) )
				return art;

			return Prettify( item.GetType().Name );
		}

		// The same name for an art alone, which is what the picker needs when it
		// shows the recorded original: that art no longer has to be the item's own.
		public static string BaseName( int itemID )
		{
			if ( itemID <= 0 )
				return "";

			string art = TileData.ItemTable[itemID & TileData.MaxItemValue].Name;

			if ( !string.IsNullOrEmpty( art ) )
				return TitleCase( art.Trim() );

			return "";
		}

		// "leather gorget" -> "Leather Gorget"
		private static string TitleCase( string text )
		{
			char[] chars = text.ToCharArray();
			bool start = true;

			for ( int i = 0; i < chars.Length; i++ )
			{
				if ( start )
					chars[i] = char.ToUpper( chars[i] );

				start = char.IsWhiteSpace( chars[i] );
			}

			return new string( chars );
		}

		// PlateGorget -> Plate Gorget
		private static string Prettify( string name )
		{
			StringBuilder sb = new StringBuilder();

			for ( int i = 0; i < name.Length; i++ )
			{
				char c = name[i];

				if ( i > 0 && char.IsUpper( c ) && !char.IsUpper( name[i - 1] ) )
					sb.Append( ' ' );

				sb.Append( c );
			}

			return sb.ToString();
		}
	}
}
