using System;
using Server;
using Server.Targeting;

namespace Server.Items
{
	// Shared behaviour for anything that opens the transmogrify picker - the GM test
	// scroll and the Paragon-dropped gem. Both are single use: TransmogrifyGump
	// spends the tool when a change is applied - a new appearance or a rename on
	// its own - not when the target is chosen, so a bad target, or closing the
	// picker, costs nothing.
	public abstract class TransmogrifyTool : Item
	{
		public TransmogrifyTool( int itemID ) : base( itemID )
		{
		}

		// Public, and with the serialisation pair declared, so the shard's startup
		// verifier (Main.VerifyType) stays quiet. Neither writes anything: subclasses
		// own their own version int.
		public TransmogrifyTool( Serial serial ) : base( serial )
		{
		}

		public override void Serialize( GenericWriter writer )
		{
			base.Serialize( writer );
		}

		public override void Deserialize( GenericReader reader )
		{
			base.Deserialize( reader );
		}

		// The item has to be on the player: worn, or carried inside their backpack
		// (nested bags inside the pack count too). Anything in the bank, in another
		// container, or lying in the world is refused.
		public static bool CanReach( Mobile from, Item item )
		{
			if ( from == null || item == null || item.Deleted )
				return false;

			if ( item.Parent == from )
				return true;

			return from.Backpack != null && item.IsChildOf( from.Backpack );
		}

		// Changes only the appearance. When GraphicID was simply mirroring ItemID
		// (the normal case for armour, shields and weapons), keep it in step too so
		// weapon animation and paperdoll art follow the new shape. A custom
		// GraphicID - modded art or a light's lit/unlit state - is left alone.
		public static void SetAppearance( Item item, int itemID )
		{
			// Zero is allowed: it is the blank graphic a worn hidden item carries.
			if ( item == null || item.Deleted || itemID < 0 || item.ItemID == itemID )
				return;

			bool syncGraphic = item.GraphicID == item.ItemID;

			if ( syncGraphic )
				item.GraphicID = itemID;

			item.ItemID = itemID;
		}

		// The option-aware version: the appearance plus the voice that belongs to
		// it. A weapon's strike and miss sounds live on its class, not on its art,
		// so a whip reshaped into a club would otherwise keep cracking. The sounds
		// are applied even when the art is already the one picked, which lets an
		// item transmogrified before this rule existed be put right by applying its
		// current shape again.
		public static void SetAppearance( Item item, TransmogrifyOption option )
		{
			if ( item == null || item.Deleted || option == null )
				return;

			SetAppearance( item, option.ItemID );

			if ( option.HasSounds )
				SetWeaponSounds( item, option.HitSound, option.MissSound );
		}

		// Puts a weapon's hit and miss sounds to a given pair. Harmless on anything
		// that is not a weapon; -1 restores the class defaults.
		public static void SetWeaponSounds( Item item, int hitSound, int missSound )
		{
			BaseWeapon weapon = item as BaseWeapon;

			if ( weapon == null || weapon.Deleted )
				return;

			weapon.HitSound = hitSound;
			weapon.MissSound = missSound;
		}

		public override void OnDoubleClick( Mobile from )
		{
			if ( Deleted || from == null || from.Deleted )
				return;

			if ( !IsChildOf( from.Backpack ) && !from.InRange( GetWorldLocation(), 2 ) )
			{
				from.SendLocalizedMessage( 500446 ); // That is too far away.
				return;
			}

			from.SendMessage( "Target the armor, clothing, weapon, or trinket whose appearance you wish to change." );
			from.Target = new ChooseTarget( this );
		}

		private class ChooseTarget : Target
		{
			private readonly Item m_Tool;

			public ChooseTarget( Item tool ) : base( 4, false, TargetFlags.None )
			{
				m_Tool = tool;
			}

			protected override void OnTarget( Mobile from, object targeted )
			{
				if ( m_Tool == null || m_Tool.Deleted )
					return;

				Item item = targeted as Item;

				if ( item == null || item.Deleted || !TransmogrifyCatalog.CanReshape( item ) )
				{
					from.SendMessage( "That item cannot be reshaped." );
					return;
				}

				if ( !TransmogrifyTool.CanReach( from, item ) )
				{
					from.SendMessage( "You can only change equipment you are wearing or carrying." );
					return;
				}

				int count = TransmogrifyCatalog.CountFor( item );

				if ( count == 0 )
				{
					from.SendMessage( 0x22, "Nothing can be changed into that slot ({0}). Catalog: {1} appearances across {2} slots.",
						item.Layer, TransmogrifyCatalog.TotalCount, TransmogrifyCatalog.SlotCount );
					return;
				}

				// Send the picker first, then ask for the paperdoll: the window request
				// has to land after the gump or some clients show it and drop it again.
				TransmogrifyGump gump = new TransmogrifyGump( from, item, m_Tool );

				from.SendGump( gump );

				gump.OpenPaperdoll( from );
			}
		}
	}
}
