using System;
using System.Collections.Generic;
using Server;
using Server.Items;
using Server.Gumps;
using Server.Prompts;
using Server.Network;
using Server.ContextMenus;
using Server.Multis;

namespace Server.Mobiles
{
	public class ChangeRumorMessagePrompt : Prompt
	{
		private PlayerBarkeeper m_Barkeeper;
		private int m_RumorIndex;

		public ChangeRumorMessagePrompt( PlayerBarkeeper barkeeper, int rumorIndex )
		{
			m_Barkeeper = barkeeper;
			m_RumorIndex = rumorIndex;
		}

		public override void OnCancel( Mobile from )
		{
			OnResponse( from, "" );
		}

		public override void OnResponse( Mobile from, string text )
		{
			if( text.Length > 130 )
				text = text.Substring( 0, 130 );

			m_Barkeeper.EndChangeRumor( from, m_RumorIndex, text );
		}
	}

	public class ChangeRumorKeywordPrompt : Prompt
	{
		private PlayerBarkeeper m_Barkeeper;
		private int m_RumorIndex;

		public ChangeRumorKeywordPrompt( PlayerBarkeeper barkeeper, int rumorIndex )
		{
			m_Barkeeper = barkeeper;
			m_RumorIndex = rumorIndex;
		}

		public override void OnCancel( Mobile from )
		{
			OnResponse( from, "" );
		}

		public override void OnResponse( Mobile from, string text )
		{
			if( text.Length > 130 )
				text = text.Substring( 0, 130 );

			m_Barkeeper.EndChangeKeyword( from, m_RumorIndex, text );
		}
	}

	public class ChangeTipMessagePrompt : Prompt
	{
		private PlayerBarkeeper m_Barkeeper;

		public ChangeTipMessagePrompt( PlayerBarkeeper barkeeper )
		{
			m_Barkeeper = barkeeper;
		}

		public override void OnCancel( Mobile from )
		{
			OnResponse( from, "" );
		}

		public override void OnResponse( Mobile from, string text )
		{
			if ( text.Length > 130 )
				text = text.Substring( 0, 130 );

			m_Barkeeper.EndChangeTip( from, text );
		}
	}

	public class BarkeeperRumor
	{
		private string m_Message;
		private string m_Keyword;

		public string Message{ get{ return m_Message; } set{ m_Message = value; } }
		public string Keyword{ get{ return m_Keyword; } set{ m_Keyword = value; } }

		public BarkeeperRumor( string message, string keyword )
		{
			m_Message = message;
			m_Keyword = keyword;
		}

		public static BarkeeperRumor Deserialize( GenericReader reader )
		{
			if ( !reader.ReadBool() )
				return null;

			return new BarkeeperRumor( reader.ReadString(), reader.ReadString() );
		}

		public static void Serialize( GenericWriter writer, BarkeeperRumor rumor )
		{
			if ( rumor == null )
			{
				writer.Write( false );
			}
			else
			{
				writer.Write( true );
				writer.Write( rumor.m_Message );
				writer.Write( rumor.m_Keyword );
			}
		}
	}

	public class ManageBarkeeperEntry : ContextMenuEntry
	{
		private Mobile m_From;
		private PlayerBarkeeper m_Barkeeper;

		public ManageBarkeeperEntry( Mobile from, PlayerBarkeeper barkeeper ) : base( 6151, 12 )
		{
			m_From = from;
			m_Barkeeper = barkeeper;
		}

		public override void OnClick()
		{
			m_Barkeeper.BeginManagement( m_From );
		}
	}

	public class PlayerBarkeeper : BaseVendor
	{
		private Mobile m_Owner;
		private BaseHouse m_House;
		private string m_TipMessage;

		// Whether the barkeep keeps the tavern stock. Vanilla tied the shop to the
		// job title, #311 made it always on and #312 gives the owner a switch.
		private bool m_Vending = true;

		private BarkeeperRumor[] m_Rumors;

		[CommandProperty( AccessLevel.GameMaster )]
		public Mobile Owner
		{
			get{ return m_Owner; }
			set{ m_Owner = value; }
		}

		public BaseHouse House
		{
			get{ return m_House; }
			set
			{
				if ( m_House != null )
					m_House.PlayerBarkeepers.Remove( this );

				if ( value != null )
					value.PlayerBarkeepers.Add( this );

				m_House = value;
			}
		}

		[CommandProperty( AccessLevel.GameMaster )]
		public string TipMessage
		{
			get{ return m_TipMessage; }
			set{ m_TipMessage = value; }
		}

		// Owner switch behind the main menu's "Vending: Enabled/Disabled" row.
		[CommandProperty( AccessLevel.GameMaster )]
		public bool Vending
		{
			get{ return m_Vending; }
			set
			{
				if ( m_Vending == value )
					return;

				m_Vending = value;
				LoadSBInfo();
			}
		}

		public override bool IsActiveBuyer{ get{ return false; } }
		public override bool IsActiveSeller{ get{ return ( m_SBInfos.Count > 0 ); } }

		public override bool DisallowAllMoves{ get{ return true; } }
		public override bool NoHouseRestrictions{ get{ return true; } }

		public BarkeeperRumor[] Rumors{ get{ return m_Rumors; } }

		public override bool GetGender()
		{
			return false; // always starts as male
		}

		public override void InitOutfit()
		{
			base.InitOutfit();

			AddItem( new HalfApron( RandomBrightHue() ) );

			Container pack = this.Backpack;

			if ( pack != null )
				pack.Delete();
		}

		public override void InitBody()
		{
			base.InitBody();

			Hue = 0x83F4; // hue is not random

			Container pack = this.Backpack;

			if ( pack != null )
				pack.Delete();
		}

		public PlayerBarkeeper( Mobile owner, BaseHouse house ) : base( "the barkeeper" )
		{
			m_Owner = owner;
			House = house;
			m_Rumors = new BarkeeperRumor[3];

			LoadSBInfo();
		}

		public override bool HandlesOnSpeech(Mobile from)
		{
			if ( InRange( from, 3 ) )
				return true;

			return base.HandlesOnSpeech (from);
		}

		public override void OnAfterDelete()
		{
			base.OnAfterDelete();

			House = null;
		}

		public override bool OnBeforeDeath()
		{
			if ( !base.OnBeforeDeath() )
				return false;

			Item shoes = this.FindItemOnLayer( Layer.Shoes );

			if ( shoes is Sandals )
				shoes.Hue = 0;

			return true;
		}

		public override void OnSpeech( SpeechEventArgs e )
		{
			base.OnSpeech( e );

			if ( !e.Handled && InRange( e.Mobile, 3 ) )
			{
				for ( int i = 0; i < m_Rumors.Length; ++i )
				{
					BarkeeperRumor rumor = m_Rumors[i];

					if ( rumor == null )
						continue;

					string keyword = rumor.Keyword;

					if ( keyword == null || (keyword = keyword.Trim()).Length == 0 )
						continue;

					if ( Insensitive.Equals( keyword, e.Speech ) )
					{
						string message = rumor.Message;

						if ( message == null || (message = message.Trim()).Length == 0 )
							continue;

						PublicOverheadMessage( MessageType.Regular, SpeechHue, false, message );
					}
				}
			}
		}

		public override bool CheckGold( Mobile from, Item dropped )
		{
			if ( dropped is Gold )
			{
				Gold g = (Gold)dropped;

				if ( g.Amount > 50 )
				{
					PrivateOverheadMessage( MessageType.Regular, SpeechHue, false, "I cannot accept so large a tip!", from.NetState );
				}
				else
				{
					string tip = m_TipMessage;

					if ( tip == null || (tip = tip.Trim()).Length == 0 )
					{
						PrivateOverheadMessage( MessageType.Regular, SpeechHue, false, "It would not be fair of me to take your money and not offer you information in return.", from.NetState );
					}
					else
					{
						Direction = GetDirectionTo( from );
						PrivateOverheadMessage( MessageType.Regular, SpeechHue, false, tip, from.NetState );

						g.Delete();
						return true;
					}
				}
			}

			return false;
		}

		public bool IsOwner( Mobile from )
		{
			if ( from == null || from.Deleted || this.Deleted )
				return false;

			if ( from.AccessLevel > AccessLevel.GameMaster )
				return true;

			return ( m_Owner == from );
		}

		// A barkeep serves anyone who can reach the bar, so the civilian restrictions
		// in BaseVendor.CheckVendorAccess are deliberately not applied: being a
		// criminal or a murderer (Kills > 0), a fugitive, a death knight, a syth or an
		// evil-blooded race is no reason to refuse food and drink. This is the single
		// gate behind the Buy context entry, VendorBuy and OnBuyItems, so without this
		// override a wanted guest was answered with "I have no business with you."
		// while an admin (who bypasses the gate) could buy normally.
		// The rest of the base rule is kept verbatim: the staff bypass, the buyer must
		// be alive and unblessed, and the barkeep must be able to see the buyer with a
		// clear line of sight. The guild-master membership rule is not repeated because
		// a PlayerBarkeeper can never be a BaseGuildmaster.
		public override bool CheckVendorAccess( Mobile from, bool skipGuildCheck = false )
		{
			PlayerMobile pm = ( from as PlayerMobile );

			if ( pm == null || Deleted || from.Deleted )
				return false;

			if ( AccessLevel.Counselor <= pm.AccessLevel ) // Staff can always buy
				return true;

			if ( !from.Alive || from.Blessed )
				return false;

			if ( !( this.CanSee( from ) ) || !( this.InLOS( from ) ) )
				return false;

			return true;
		}

		public override void GetContextMenuEntries( Mobile from, List<ContextMenuEntry> list )
		{
			base.GetContextMenuEntries( from, list );

			if ( IsOwner( from ) && from.InLOS( this ) )
				list.Add( new ManageBarkeeperEntry( from, this ) );
		}

		public void BeginManagement( Mobile from )
		{
			if ( !IsOwner( from ) )
				return;

			// Every barkeep window is rebuilt from the current state, so a copy left
			// open from an earlier visit is dropped before the menu is sent again.
			BarkeeperGumpBase.CloseAll( from );
			from.SendGump( new BarkeeperGump( from, this ) );
		}

		public void Dismiss()
		{
			Delete();
		}

		// "Relocate Barkeep": move the NPC onto the owner's tile and turn it the same
		// way, but only inside the barkeep's own house land. The distance limit is the
		// lawn/yard tools' one (Remodeling.IsWithinHouseLand: the house footprint grown
		// by Remodeling.Left/Right/Front/Back, 15 tiles per side), and the player has to
		// own or co-own that house — the same pair of tests LawnTarget.ValidatePlacement
		// runs before it lets a yard item be placed.
		// The house association only changes when the new spot is inside a house the
		// relocating owner owns — BaseHouse deletes every barkeep in its list when it
		// decays, so a barkeep parked in somebody else's house must not join that list.
		public bool RelocateBarkeep( Mobile from )
		{
			if ( !IsOwner( from ) || from.Deleted || from.Map == null || from.Map == Map.Internal )
				return false;

			if ( Deleted || Map == Map.Internal )
				return false;

			// The house the barkeep is standing in, or the house it is registered to
			// when it is already out on the yard.
			BaseHouse land = BaseHouse.FindHouseAt( this );

			if ( land == null )
				land = House;

			if ( land == null || !land.IsCoOwner( from ) || !Server.Misc.Remodeling.IsWithinHouseLand( land, from.Location ) )
			{
				from.SendMessage( "You can only relocate your barkeep within your land!" );
				return false;
			}

			Direction = from.Direction & Direction.Mask;

			MoveToWorld( from.Location, from.Map );

			// Home is deliberately left alone. A barkeep never walks (DisallowAllMoves),
			// and a real Home point makes the [buildworld clean-up treat it as a world
			// spawn (Build.cs deletes BaseCreatures with Home.X > 0), which is exactly
			// how relocated barkeeps used to vanish on [updateserver.

			BaseHouse house = BaseHouse.FindHouseAt( this );

			if ( house != null && house != House && house.IsOwner( from ) )
				House = house;

			ProcessDelta();
			return true;
		}

		// "Vending": flips the tavern stock on or off. LoadSBInfo rebuilds the buy
		// and sell lists immediately, so the barkeep stops (or resumes) trading on
		// the spot.
		public void ToggleVending( Mobile from )
		{
			if ( !IsOwner( from ) )
				return;

			m_Vending = !m_Vending;
			LoadSBInfo();
		}

		public void BeginChangeRumor( Mobile from, int index )
		{
			if ( index < 0 || index >= m_Rumors.Length || !IsOwner( from ) )
				return;

			from.Prompt = new ChangeRumorMessagePrompt( this, index );
			PrivateOverheadMessage( MessageType.Regular, SpeechHue, false, "Say what news you would like me to tell our guests.", from.NetState );
		}

		public void EndChangeRumor( Mobile from, int index, string text )
		{
			if ( index < 0 || index >= m_Rumors.Length )
				return;

			if ( m_Rumors[index] == null )
				m_Rumors[index] = new BarkeeperRumor( text, null );
			else
				m_Rumors[index].Message = text;

			from.Prompt = new ChangeRumorKeywordPrompt( this, index );
			PrivateOverheadMessage( MessageType.Regular, SpeechHue, false, "What keyword should a guest say to me to get this news?", from.NetState );
		}

		public void EndChangeKeyword( Mobile from, int index, string text )
		{
			if ( index < 0 || index >= m_Rumors.Length )
				return;

			if ( m_Rumors[index] == null )
				m_Rumors[index] = new BarkeeperRumor( null, text );
			else
				m_Rumors[index].Keyword = text;

			PrivateOverheadMessage( MessageType.Regular, SpeechHue, false, "I'll pass on the message.", from.NetState );

			ReopenMessageMenu( from );
		}

		public void RemoveRumor( Mobile from, int index )
		{
			if ( index < 0 || index >= m_Rumors.Length || !IsOwner( from ) )
				return;

			m_Rumors[index] = null;
		}

		public void BeginChangeTip( Mobile from )
		{
			if ( !IsOwner( from ) )
				return;

			from.Prompt = new ChangeTipMessagePrompt( this );
			PrivateOverheadMessage( MessageType.Regular, SpeechHue, false, "Say what you want me to tell guests when they give me a good tip.", from.NetState );
		}

		public void EndChangeTip( Mobile from, string text )
		{
			m_TipMessage = text;
			PrivateOverheadMessage( MessageType.Regular, SpeechHue, false, "I'll say that to anyone who gives me a good tip.", from.NetState );

			ReopenMessageMenu( from );
		}

		public void RemoveTip( Mobile from )
		{
			if ( !IsOwner( from ) )
				return;

			m_TipMessage = null;
		}

		// The prompt window replaces the menu, so the Message Control sub-menu is
		// sent again once a message or tip has been saved.
		private void ReopenMessageMenu( Mobile from )
		{
			BarkeeperGumpBase.CloseAll( from );

			if ( IsOwner( from ) )
				from.SendGump( new BarkeeperMessageGump( from, this ) );
		}

		// The "Title" list is gone: the owner types a name and a title in the
		// Name & Title panel, exactly like the henchman customization. Both values
		// live on the mobile, so they are saved with the barkeep automatically.
		public void EndChangeName( Mobile from, string name, string title )
		{
			Name = name;
			Title = title;
			InvalidateProperties();
		}

		// Chat colour: the confirmed hue becomes SpeechHue, and the barkeep speaks
		// one of the same three lines the henchman customization uses so the player
		// sees the colour in the NPC's own overhead text straight away.
		public void EndChangeChatHue( Mobile from, int hue )
		{
			SpeechHue = hue;

			Say( ChatLines[Utility.Random( ChatLines.Length )] );
			from.SendSound( 0x248 );
		}

		private static readonly string[] ChatLines = new string[]
		{
			"Ever notice no one has ever seen a baby mongbat?",
			"What does 'recsu recdu' even mean?",
			"Lovely weather we're having."
		};

		public void SetHair( int itemID, int hue )
		{
			if ( hue <= 0 )
				hue = 1102;

			// Zero first so the client is told about the change even when the new
			// style is the one already worn (the henchman gumps do the same).
			HairItemID = 0;
			ProcessDelta();
			HairItemID = itemID;
			HairHue = hue;
			ProcessDelta();
		}

		public void SetFacialHair( int itemID, int hue )
		{
			if ( Female && itemID != 0 )
				return;

			if ( hue <= 0 )
				hue = ( HairHue > 0 ? HairHue : 1102 );

			FacialHairItemID = 0;
			ProcessDelta();
			FacialHairItemID = itemID;
			FacialHairHue = hue;
			ProcessDelta();
		}

		public void SetSkin( int hue )
		{
			Hue = hue;
			ProcessDelta();
		}

		// Gender no longer renames the NPC. A female barkeep can wear female-only
		// armour and clothing now that the owner can dress the paperdoll, so a
		// switch to male is refused while such a piece is worn (same rule as the
		// henchman gender panel).
		public bool SetGender( Mobile from, bool female )
		{
			if ( Female == female )
				return true;

			if ( !female && HasFemaleOnlyGear() )
				return false;

			Female = female;
			BodyValue = ( female ? 401 : 400 );

			if ( female )
			{
				FacialHairItemID = 0;
				FacialHairHue = 0;
			}

			ProcessDelta();
			ResendBodyToClients();
			return true;
		}

		public bool HasFemaleOnlyGear()
		{
			foreach ( Item item in this.Items )
			{
				BaseArmor armor = item as BaseArmor;

				if ( armor != null && !armor.AllowMaleWearer )
					return true;

				BaseClothing clothing = item as BaseClothing;

				if ( clothing != null && !clothing.AllowMaleWearer )
					return true;
			}

			return false;
		}

		// The client only recomputes its cached Mobile.IsFemale when it creates a
		// mobile, so a body-only update leaves the paperdoll on the old gender. The
		// remove/re-add makes it rebuild the NPC from the current body (see #227).
		public void ResendBodyToClients()
		{
			if ( Deleted )
				return;

			SendRemovePacket();
			SendIncomingPacket();
		}

		// Owners may add and remove gear on the barkeep's paperdoll. Base Mobile only
		// allows self/GM, which rejects every owner equip request (0x75), lift and
		// paperdoll drop; PlayerVendor, Mannequin and the henchmen all override the
		// same three methods for their owners.
		public override bool AllowEquipFrom( Mobile mob )
		{
			if ( IsOwner( mob ) )
				return true;

			return base.AllowEquipFrom( mob );
		}

		public override bool CheckNonlocalLift( Mobile from, Item item )
		{
			if ( IsOwner( from ) )
				return true;

			return base.CheckNonlocalLift( from, item );
		}

		public override bool CheckNonlocalDrop( Mobile from, Item item, Item target )
		{
			if ( IsOwner( from ) )
				return true;

			return base.CheckNonlocalDrop( from, item, target );
		}

		// The hair, facial hair and mount slots belong to the appearance panels and
		// the mount system, and a container would turn the barkeep into a pack
		// animal, so paperdoll drops only ever attach ordinary gear.
		public override bool EquipItem( Item item )
		{
			if ( item == null || item.Deleted || item is Container )
				return false;

			Layer layer = item.Layer;

			if ( layer == Layer.Invalid || layer == Layer.Hair || layer == Layer.FacialHair || layer == Layer.Mount || layer == Layer.Backpack )
				return false;

			return base.EquipItem( item );
		}

		// A drop straight onto the barkeep is treated as "put this on" for the
		// owner, so a piece the client does not turn into a paperdoll equip request
		// still lands on the NPC instead of bouncing. Gold keeps the tip handling in
		// CheckGold, and occupied layers are left to bounce so nothing is replaced
		// behind the player's back.
		public override bool OnDragDrop( Mobile from, Item dropped )
		{
			if ( IsOwner( from ) && dropped != null && !dropped.Deleted && !( dropped is Gold )
				&& dropped.Layer != Layer.Invalid && FindItemOnLayer( dropped.Layer ) == null )
			{
				if ( EquipItem( dropped ) )
					return true;
			}

			return base.OnDragDrop( from, dropped );
		}

		private List<SBInfo> m_SBInfos = new List<SBInfo>(); 
		protected override List<SBInfo> SBInfos{ get { return m_SBInfos; } } 

		// The free-form title no longer decides whether the barkeep sells food and
		// drink; the owner's Vending switch does (#312), and it starts enabled.
		public override void InitSBInfo( Mobile m )
		{
			if ( m_Vending )
			{
				if ( m_SBInfos.Count == 0 )
					m_SBInfos.Add( new MyStock() );
			}
			else
			{
				m_SBInfos.Clear();
			}
		}

		public class MyStock: SBInfo
		{
			private List<GenericBuyInfo> m_BuyInfo = new InternalBuyInfo();
			private IShopSellInfo m_SellInfo = new InternalSellInfo();

			public MyStock()
			{
			}

			public override IShopSellInfo SellInfo { get { return m_SellInfo; } }
			public override List<GenericBuyInfo> BuyInfo { get { return m_BuyInfo; } }

			public class InternalBuyInfo : List<GenericBuyInfo>
			{
				public InternalBuyInfo()
				{
					ItemInformation.GetSellList( m_Merchant, this, 	ItemSalesInfo.Category.None,		ItemSalesInfo.Material.None,		ItemSalesInfo.Market.Tavern,	ItemSalesInfo.World.None,	null	 );
					ItemInformation.GetSellList( m_Merchant, this, 	ItemSalesInfo.Category.Tavern,		ItemSalesInfo.Material.None,		ItemSalesInfo.Market.Cook,		ItemSalesInfo.World.None,	null	 );
					ItemInformation.GetSellList( m_Merchant, this, 	ItemSalesInfo.Category.Supply,		ItemSalesInfo.Material.None,		ItemSalesInfo.Market.Cook,		ItemSalesInfo.World.None,	null	 );
				}
			}

			public class InternalSellInfo : GenericSellInfo
			{
				public InternalSellInfo()
				{
					ItemInformation.GetBuysList( m_Merchant, this, 	ItemSalesInfo.Category.Tavern,		ItemSalesInfo.Material.None,		ItemSalesInfo.Market.Cook,		ItemSalesInfo.World.None,	null	 );
					ItemInformation.GetBuysList( m_Merchant, this, 	ItemSalesInfo.Category.Supply,		ItemSalesInfo.Material.None,		ItemSalesInfo.Market.Cook,		ItemSalesInfo.World.None,	null	 );
				}
			}
		}

		public PlayerBarkeeper( Serial serial ) : base( serial )
		{
		}

		public override void Serialize( GenericWriter writer )
		{
			base.Serialize( writer );

			writer.Write( (int) 2 ); // version;

			writer.Write( (Item) m_House );

			writer.Write( (Mobile) m_Owner );

			writer.WriteEncodedInt( (int) m_Rumors.Length );

			for ( int i = 0; i < m_Rumors.Length; ++i )
				BarkeeperRumor.Serialize( writer, m_Rumors[i] );

			writer.Write( (string) m_TipMessage );

			writer.Write( (bool) m_Vending );
		}

		public override void Deserialize( GenericReader reader )
		{
			base.Deserialize( reader );

			int version = reader.ReadInt();

			switch ( version )
			{
				case 2:
				case 1:
				{
					// Defensive cast: a house serial that was reused by a non-house item
					// would throw InvalidCastException here, and a throw in Deserialize
					// aborts the whole world load (World.Load then offers to delete every
					// object of that type). A missing house only drops the association.
					House = ( reader.ReadItem() as BaseHouse );

					goto case 0;
				}
				case 0:
				{
					m_Owner = reader.ReadMobile();

					m_Rumors = new BarkeeperRumor[reader.ReadEncodedInt()];

					for ( int i = 0; i < m_Rumors.Length; ++i )
						m_Rumors[i] = BarkeeperRumor.Deserialize( reader );

					m_TipMessage = reader.ReadString();

					break;
				}
			}

			// Version 2 added the Vending switch. Older barkeeps keep selling, which
			// is exactly what #311 made them do.
			if ( version >= 2 )
				m_Vending = reader.ReadBool();

			// A barkeep is a fixture of its house, not a wandering spawn. Older saves
			// can carry a Home point written by the old Relocate Barkeep code, and
			// Build.cs deletes BaseCreatures with Home.X > 0 on every [buildworld (which
			// [UpdateServer runs after restarting), so any stored Home is cleared here.
			Home = Point3D.Zero;

			if ( version < 1 )
				Timer.DelayCall( TimeSpan.Zero, new TimerCallback( UpgradeFromVersion0 ) );
		}

		private void UpgradeFromVersion0()
		{
			House = BaseHouse.FindHouseAt( this );
		}
	}
}
