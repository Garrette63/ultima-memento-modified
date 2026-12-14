using System;
using Server;
using Server.Network;
using System.Text;
using Server.Misc;
using Server.Regions;
using Server.Mobiles;
using System.Collections;
using System.Collections.Generic;
using Server.Accounting;

namespace Server.Items
{
	public class HenchmanItem : Item
	{
		public int HenchSerial;
		public int HenchTimer;
		public int HenchWeaponID;
		public int HenchShieldID;
		public int HenchHelmID;
		public int HenchArmorType;
		public int HenchWeaponType;
		public int HenchCloakColor;
		public int HenchCloak;
		public int HenchRobe;
		public int HenchHatColor;
		public int HenchGloves;
		public int HenchSpeech;
		public int HenchDead;
		public int HenchBody;
		public int HenchHue;
		public int HenchHair;
		public int HenchHairHue;
		public int HenchBeard;
		public int HenchBeardHue;
		public int HenchMount;
		public int HenchGearColor;
		public string HenchName;
		public string HenchTitle;
		public int HenchBandages;

		// Equipment currently worn by, or stashed for, this henchman. While the
		// henchman is dismissed these items are kept parentless in Map.Internal
		// and referenced from here, so they survive death/dismissal/resummon.
		public List<Item> HenchEquipment = new List<Item>();

		// True once the default gear has been generated (or legacy gear saved).
		// Prevents a player from stripping/selling the defaults and resummoning
		// for a fresh free set every time.
		public bool HenchGearMade;

		// True once the player has lifted a piece of gear off the henchman by
		// hand, as opposed to the item being destroyed while the deed still
		// owned it. While this is set an empty stash is never refilled,
		// otherwise the guard above could be bypassed by stripping everything
		// and resummoning.
		public bool HenchGearTaken;

		[CommandProperty(AccessLevel.Owner)]
		public int Hench_Serial { get { return HenchSerial; } set { HenchSerial = value; InvalidateProperties(); } }

		[CommandProperty(AccessLevel.Owner)]
		public int Hench_Timer { get { return HenchTimer; } set { HenchTimer = value; InvalidateProperties(); } }

		[CommandProperty(AccessLevel.Owner)]
		public int Hench_WeaponID { get { return HenchWeaponID; } set { HenchWeaponID = value; InvalidateProperties(); } }

		[CommandProperty(AccessLevel.Owner)]
		public int Hench_ShieldID { get { return HenchShieldID; } set { HenchShieldID = value; InvalidateProperties(); } }

		[CommandProperty(AccessLevel.Owner)]
		public int Hench_HelmID { get { return HenchHelmID; } set { HenchHelmID = value; InvalidateProperties(); } }

		[CommandProperty(AccessLevel.Owner)]
		public int Hench_ArmorType { get { return HenchArmorType; } set { HenchArmorType = value; InvalidateProperties(); } }

		[CommandProperty(AccessLevel.Owner)]
		public int Hench_WeaponType { get { return HenchWeaponType; } set { HenchWeaponType = value; InvalidateProperties(); } }

		[CommandProperty(AccessLevel.Owner)]
		public int Hench_CloakColor { get { return HenchCloakColor; } set { HenchCloakColor = value; InvalidateProperties(); } }

		[CommandProperty(AccessLevel.Owner)]
		public int Hench_Cloak { get { return HenchCloak; } set { HenchCloak = value; InvalidateProperties(); } }

		[CommandProperty(AccessLevel.Owner)]
		public int Hench_Robe { get { return HenchRobe; } set { HenchRobe = value; InvalidateProperties(); } }

		[CommandProperty(AccessLevel.Owner)]
		public int Hench_HatColor { get { return HenchHatColor; } set { HenchHatColor = value; InvalidateProperties(); } }

		[CommandProperty(AccessLevel.Owner)]
		public int Hench_Gloves { get { return HenchGloves; } set { HenchGloves = value; InvalidateProperties(); } }

		[CommandProperty(AccessLevel.Owner)]
		public int Hench_Speech { get { return HenchSpeech; } set { HenchSpeech = value; InvalidateProperties(); } }

		[CommandProperty(AccessLevel.Owner)]
		public int Hench_Dead { get { return HenchDead; } set { HenchDead = value; InvalidateProperties(); } }

		[CommandProperty(AccessLevel.Owner)]
		public int Hench_Body { get { return HenchBody; } set { HenchBody = value; InvalidateProperties(); } }

		[CommandProperty(AccessLevel.Owner)]
		public int Hench_Hue { get { return HenchHue; } set { HenchHue = value; InvalidateProperties(); } }

		[CommandProperty(AccessLevel.Owner)]
		public int Hench_Hair { get { return HenchHair; } set { HenchHair = value; InvalidateProperties(); } }

		[CommandProperty(AccessLevel.Owner)]
		public int Hench_HairHue { get { return HenchHairHue; } set { HenchHairHue = value; InvalidateProperties(); } }

		[CommandProperty(AccessLevel.Owner)]
		public int Hench_Beard { get { return HenchBeard; } set { HenchBeard = value; InvalidateProperties(); } }

		[CommandProperty(AccessLevel.Owner)]
		public int Hench_BeardHue { get { return HenchBeardHue; } set { HenchBeardHue = value; InvalidateProperties(); } }

		[CommandProperty(AccessLevel.Owner)]
		public int Hench_Mount { get { return HenchMount; } set { HenchMount = value; InvalidateProperties(); } }

		[CommandProperty(AccessLevel.Owner)]
		public int Hench_GearColor { get { return HenchGearColor; } set { HenchGearColor = value; InvalidateProperties(); } }

		[CommandProperty(AccessLevel.Owner)]
		public string Hench_Name { get { return HenchName; } set { HenchName = value; InvalidateProperties(); } }

		[CommandProperty(AccessLevel.Owner)]
		public string Hench_Title { get { return HenchTitle; } set { HenchTitle = value; InvalidateProperties(); } }

		[CommandProperty(AccessLevel.Owner)]
		public int Hench_Bandages { get { return HenchBandages; } set { HenchBandages = value; InvalidateProperties(); } }

		// Staff repair switch for a deed whose gear was destroyed while the deed
		// still owned it (e.g. before the stash was protected from the orphan
		// cleanup). Clearing it also clears Hench_GearTaken, so the next summon
		// rebuilds the default outfit instead of leaving the henchman naked.
		[CommandProperty(AccessLevel.Owner)]
		public bool Hench_GearMade { get { return HenchGearMade; } set { HenchGearMade = value; if ( !value ){ HenchGearTaken = false; } InvalidateProperties(); } }

		[CommandProperty(AccessLevel.Owner)]
		public bool Hench_GearTaken { get { return HenchGearTaken; } set { HenchGearTaken = value; InvalidateProperties(); } }

		// How many equipment items the deed currently owns, so a staff member can
		// confirm a stash (or a loss) without opening the save files.
		[CommandProperty(AccessLevel.Owner)]
		public int Hench_GearCount
		{
			get
			{
				if ( HenchEquipment == null )
					return 0;

				int count = 0;

				for ( int i = 0; i < HenchEquipment.Count; ++i )
				{
					if ( HenchEquipment[i] != null && !HenchEquipment[i].Deleted )
						++count;
				}

				return count;
			}
		}

		[Constructable]
		public HenchmanItem() : base( 0xE2D )
		{
			if ( HenchBody > 0 ){} else { HenchTimer = 300; }
			if ( HenchBody > 0 ){} else { HenchBody = Utility.RandomList( 400, 400, 401 ); }
			if ( HenchSpeech > 0 ){} else { HenchSpeech = Utility.RandomDyedHue(); }
			if ( HenchTitle == null ){ HenchTitle = TavernPatrons.GetTitle(); }
			if ( HenchHue > 0 ){} else { HenchHue = Utility.RandomSkinColor(); }
			if ( HenchHairHue > 0 ){} else { HenchHairHue = Utility.RandomHairHue(); }
			if ( HenchHair > 0 ){} else { HenchHair = Utility.RandomList( 0x203B, 0x203C, 0x203D, 0x2044, 0x2045, 0x2047, 0x2049, 0x204A ); }

			// New human henchmen get a random beard that matches their hair
			// colour. Creature deeds do not use these fields.
			if ( !(this is HenchmanMonsterItem) )
			{
				if ( HenchBody == 401 )
				{
					HenchBeard = 0;
					HenchBeardHue = 0;
				}
				else if ( HenchBeard <= 0 )
				{
					HenchBeard = Utility.RandomList( 0x2041, 0x203F, 0x204B, 0x203E, 0x204C, 0x2040, 0x204D );
					HenchBeardHue = HenchHairHue;
				}
			}

			if ( HenchName == null )
			{
				if ( HenchBody == 400 ){ HenchName = NameList.RandomName( "male" ); }
				else { HenchName = NameList.RandomName( "female" ); }
			}

			// A newly created henchman rides a horse until its owner picks a
			// different mount in the customization menu. The guard is on the
			// enum range rather than "> 0" so a future slot 0 (or the existing
			// None value) can never be silently rewritten to a horse.
			if ( HenchMount >= 0 && HenchMount < Server.Mobiles.HenchMount.Count ){} else { HenchMount = (int)HenchMountType.Horse; }


			// The deed is the only way to get the henchman back, so it is
			// always blessed: it stays with the owner through death instead
			// of dropping as loot. The creature/fighter/archer/wizard deeds
			// all derive from this constructor.
			LootType = LootType.Blessed;

			Name = "henchman";
			Weight = 1.0;
		}

		public HenchmanItem( Serial serial ) : base( serial )
		{
		}

		public override void OnDoubleClick( Mobile from )
		{
			if ( HenchSerial != 0 )
			{
				Mobile oldHenchman = World.FindMobile( HenchSerial );
				if ( oldHenchman == null || oldHenchman.Deleted ||
					!(oldHenchman is HenchmanMonster || oldHenchman is HenchmanArcher || oldHenchman is HenchmanFighter || oldHenchman is HenchmanWizard) ||
					((BaseCreature)oldHenchman).ControlMaster != from )
				{
					HenchSerial = 0;
				}
			}

			ArrayList pets = new ArrayList();
			foreach ( Mobile m in World.Mobiles.Values )
			{
				if ( m is HenchmanMonster || m is HenchmanArcher || m is HenchmanFighter || m is HenchmanWizard )
				{
					BaseCreature bc = (BaseCreature)m;
					if ( bc.Controlled && bc.ControlMaster == from )
						pets.Add( bc );
				}
			}

			int nFollowers = from.FollowersMax - from.Followers;

			if (!IsChildOf(from.Backpack))
			{
				from.SendLocalizedMessage(1042001);
			}
			else if ( HenchDead > 0 )
			{
				from.SendMessage("They are dead and you must hire a healer to resurrect them.");
			}
			else if ( pets.Count > 1 )
			{
				from.SendMessage("You already have enough henchman in your group.");
			}
			else if ( nFollowers < 1 )
			{
				from.SendMessage("You already have enough henchman in your group.");
			}
			else if ( HenchmanFunctions.IsInRestRegion( from ) == true )
			{
				Map map = from.Map;

				int nMounted = 0;
				if ( from.Mounted == true ){ nMounted = 1; }

				// The highest non-secondary skill of the owner, floored at 31 so a
				// low-skill character still hires a usable henchman. HenchmanFunctions
				// owns the calculation because the information gump re-applies the
				// same value (stats, skills and resistances) when it is opened.
				double nSkills = HenchmanFunctions.GetOwnerSkill( from );

				int nStats = from.RawStr + from.RawDex + from.RawInt;

				BaseCreature friend = new HenchmanWizard( HenchBody, nMounted, nSkills, nStats, HenchMount );
					friend.Delete();

				if ( this is HenchmanMonsterItem ){ friend = new HenchmanMonster( HenchBody, nMounted, nSkills, nStats, HenchWeaponID, HenchShieldID ); }
				else if ( this is HenchmanWizardItem ){ friend = new HenchmanWizard( HenchBody, nMounted, nSkills, nStats, HenchMount ); }
				else if ( this is HenchmanFighterItem ){ friend = new HenchmanFighter( HenchBody, nMounted, nSkills, nStats, HenchMount ); }
				else if ( this is HenchmanArcherItem ){ friend = new HenchmanArcher( HenchBody, nMounted, nSkills, nStats, HenchMount ); }

				bool validLocation = false;
				Point3D loc = from.Location;

				for ( int j = 0; !validLocation && j < 10; ++j )
				{
					int x = from.X + Utility.Random( 3 ) - 1;
					int y = from.Y + Utility.Random( 3 ) - 1;
					int z = map.GetAverageZ( x, y );

					if ( validLocation = map.CanFit( x, y, this.Z, 16, false, false ) )
						loc = new Point3D( x, y, Z );
					else if ( validLocation = map.CanFit( x, y, z, 16, false, false ) )
						loc = new Point3D( x, y, z );
				}

				friend.ControlMaster = from;
				friend.Controlled = true;
				friend.ControlOrder = OrderType.Guard;
				friend.ControlSlots = 1;
				friend.Loyalty = 100;
				friend.Title = HenchTitle;
				friend.SpeechHue = HenchSpeech; 
				friend.Name = HenchName;
				friend.Fame = HenchTimer;
				friend.Hunger = HenchBandages;

				if ( !(this is HenchmanMonsterItem) )
				{
					friend.Hue = HenchHue;
					friend.HairItemID = HenchHair;
					friend.HairHue = HenchHairHue;
					friend.FacialHairItemID = HenchBeard;
					friend.FacialHairHue = HenchBeardHue;

					if ( HenchEquipment == null )
						HenchEquipment = new List<Item>();

					// Anything that was destroyed while the deed still owned it
					// is dropped here, so the stash and the save stay in step
					// (a later WriteItemList would drop it anyway).
					for ( int i = HenchEquipment.Count - 1; i >= 0; --i )
					{
						if ( HenchEquipment[i] == null || HenchEquipment[i].Deleted )
							HenchEquipment.RemoveAt( i );
					}

					if ( HenchEquipment.Count > 0 )
						HenchGearMade = true;

					// A deed with no gear left only needs a fresh outfit when the
					// gear was destroyed while the deed still owned it. If the
					// player ever lifted a piece himself (HenchGearTaken) the
					// anti-farm guard above stays engaged and the henchman is
					// summoned with whatever is left. Deeds broken before that
					// flag existed read as never taken, so summoning them once
					// rebuilds the default outfit and repairs them. Nothing is
					// ever generated while the stash still holds gear, so an
					// inconsistent flag can never duplicate a set.
					bool needsGear = HenchEquipment.Count == 0 && ( !HenchGearMade || !HenchGearTaken );

					if ( needsGear )
					{
						HenchmanFunctions.DressUp( this, friend, from );
						HenchmanFunctions.CaptureGear( this, friend );
						HenchGearMade = true;
					}

					HenchmanFunctions.EquipStoredGear( this, friend );
					HenchmanFunctions.NormalizeArmor( friend );

					// Start the summoned henchman at the full equipment-boosted
					// hit point, stamina and mana maxima.
					HenchmanFunctions.RefreshEquipmentPools( friend, true );
				}

				int nTime = (int)(friend.Fame/5);
				from.SendMessage("" + friend.Name + " will probably adventure with you for another " + nTime.ToString() + " minutes.");

				friend.NameColor();
				this.HenchSerial = friend.Serial;
				HenchmanFunctions.EnsureHenchClock();
				friend.MoveToWorld( loc, map );
				HenchmanFunctions.StartBandageTimer( friend );
				this.LootType = LootType.Blessed;
				this.Visible = false;

				if ( !(this is HenchmanMonsterItem) )
				{
					switch ( Utility.Random( 8 ))		   
					{
						case 0: friend.Say("I am ready for adventure."); break;
						case 1: friend.Say("Where are we off to?"); break;
						case 2: friend.Say("" + from.Name + ", I am here to serve."); break;
						case 3: friend.Say("May monsters fear our hardy band."); break;
						case 4: friend.Say("What dungeon do we dare explore?"); break;
						case 5: friend.Say("I have been waiting here too long."); break;
						case 6: friend.Say("Hello, " + from.Name + "."); break;
						case 7: friend.Say("Fame and fortune await!"); break;
					}
				}
			}
			else
			{
				from.SendMessage("You can only call your henchman from a home, inn, or tavern.");
			}
		}

        public override void AddNameProperties(ObjectPropertyList list)
		{
            base.AddNameProperties(list);
			string sInfo = ( HenchName + " " + HenchTitle ).Trim();
			list.Add( 1070722, sInfo );
			if ( HenchDead > 0 )
			{
				string sLive = HenchDead.ToString();
				list.Add( 1049644, "Resurrect For " + sLive + " Gold"); // PARENTHESIS
			}
        }

		public static void ResurrectHenchman( Mobile from )
		{
			if ( from is PlayerMobile && from.Alive )
			{
				bool giveMessage = false;
				foreach( Item i in from.Backpack.Items )
				{
					if ( i is HenchmanFighterItem )
					{
						HenchmanFighterItem friend = (HenchmanFighterItem)i;
						if ( friend.HenchDead > 0 )
						{
							friend.Name = "fighter henchman";
							friend.HenchDead = 0;
							friend.InvalidateProperties();
							giveMessage = true;
						}
					}
					else if ( i is HenchmanWizardItem )
					{
						HenchmanWizardItem friend = (HenchmanWizardItem)i;
						if ( friend.HenchDead > 0 )
						{
							friend.Name = "wizard henchman";
							friend.HenchDead = 0;
							friend.InvalidateProperties();
							giveMessage = true;
						}
					}
					else if ( i is HenchmanArcherItem )
					{
						HenchmanArcherItem friend = (HenchmanArcherItem)i;
						if ( friend.HenchDead > 0 )
						{
							friend.Name = "archer henchman";
							friend.HenchDead = 0;
							friend.InvalidateProperties();
							giveMessage = true;
						}
					}
					else if (i is HenchmanMonsterItem )
					{
						HenchmanMonsterItem friend = (HenchmanMonsterItem)i;
						if ( friend.HenchDead > 0 )
						{
							friend.Name = "creature henchman";
							friend.HenchDead = 0;
							friend.InvalidateProperties();
							giveMessage = true;
						}
					}
				}

				if ( giveMessage )
				{
					from.SendMessage("Your henchmen have been resurrected.");
					from.PlaySound( 0x214 );
					from.FixedEffect( 0x376A, 10, 16 );
				}
			}
		}

		public override void OnDelete()
		{
			// Only delete equipment that is still in our private stash. Items
			// the player removed are either in their possession or on another
			// mobile and must never be touched here.
			if ( HenchEquipment != null )
			{
				List<Item> gear = new List<Item>( HenchEquipment );

				for ( int i = 0; i < gear.Count; ++i )
				{
					Item item = gear[i];

					if ( item == null || item.Deleted )
						continue;

					if ( item.Parent == null && item.Map == Map.Internal && item.HeldBy == null )
						item.Delete();
				}
			}

			base.OnDelete();
		}

		public override void Serialize( GenericWriter writer )
		{
			base.Serialize( writer );

			if ( HenchEquipment == null )
				HenchEquipment = new List<Item>();

			writer.Write( (int) 4 ); // version
		    writer.Write( HenchSerial );
		    writer.Write( HenchTimer );
		    writer.Write( HenchWeaponID );
		    writer.Write( HenchShieldID );
		    writer.Write( HenchHelmID );
		    writer.Write( HenchArmorType );
		    writer.Write( HenchWeaponType );
		    writer.Write( HenchCloakColor );
		    writer.Write( HenchCloak );
            writer.Write( HenchSpeech );
            writer.Write( HenchDead );
            writer.Write( HenchBody );
            writer.Write( HenchHue );
            writer.Write( HenchHair );
            writer.Write( HenchHairHue );
            writer.Write( HenchGearColor );
            writer.Write( HenchName );
            writer.Write( HenchTitle );
            writer.Write( HenchBandages );
            writer.Write( HenchGearMade );
            writer.WriteItemList<Item>( HenchEquipment, true );
            writer.Write( HenchBeard );
            writer.Write( HenchBeardHue );
            writer.Write( HenchMount );
            writer.Write( HenchGearTaken );
		}

		public override void Deserialize( GenericReader reader )
		{
			base.Deserialize( reader );
			int version = reader.ReadInt();
			HenchSerial = reader.ReadInt();
			HenchTimer = reader.ReadInt();
			HenchWeaponID = reader.ReadInt();
			HenchShieldID = reader.ReadInt();
			HenchHelmID = reader.ReadInt();
			HenchArmorType = reader.ReadInt();
			HenchWeaponType = reader.ReadInt();
			HenchCloakColor = reader.ReadInt();
			HenchCloak = reader.ReadInt();
			HenchSpeech = reader.ReadInt();
			HenchDead = reader.ReadInt();
			HenchBody = reader.ReadInt();
			HenchHue = reader.ReadInt();
			HenchHair = reader.ReadInt();
			HenchHairHue = reader.ReadInt();
			HenchGearColor = reader.ReadInt();
			HenchName = reader.ReadString();
			HenchTitle = reader.ReadString();
			HenchBandages = reader.ReadInt();

			if ( version >= 1 )
			{
				HenchGearMade = reader.ReadBool();
				HenchEquipment = reader.ReadStrongItemList();
			}
			else
			{
				HenchGearMade = false;
				HenchEquipment = new List<Item>();
			}

			if ( HenchEquipment == null )
				HenchEquipment = new List<Item>();

			// Items that were destroyed while this deed still owned them are
			// dropped as soon as the world loads, so the stash and the save stay
			// in step (a later WriteItemList would drop them anyway).
			for ( int i = HenchEquipment.Count - 1; i >= 0; --i )
			{
				if ( HenchEquipment[i] == null || HenchEquipment[i].Deleted )
					HenchEquipment.RemoveAt( i );
			}

			if ( HenchEquipment.Count > 0 )
				HenchGearMade = true;

			if ( version >= 2 )
			{
				HenchBeard = reader.ReadInt();
				HenchBeardHue = reader.ReadInt();
			}
			else
			{
				HenchBeard = 0;
				HenchBeardHue = 0;
			}

			if ( version >= 3 )
			{
				HenchMount = Server.Mobiles.HenchMount.Clamp( reader.ReadInt() );
			}
			else
			{
				HenchMount = (int) HenchMountType.Horse;
			}

			if ( version >= 4 )
			{
				HenchGearTaken = reader.ReadBool();
			}
			else
			{
				// Deeds saved before this flag existed cannot tell a player
				// strip from gear destroyed while the deed owned it. Treat them
				// as never taken, so a stash that was eaten is rebuilt once
				// instead of leaving the henchman permanently naked.
				HenchGearTaken = false;
			}

			if ( HenchDead > 0 ){ HenchSerial = 0; }

			// Deeds are always blessed. Re-bless deeds saved while they
			// were regular loot so existing henchmen get the same rule.
			LootType = LootType.Blessed;
			Visible = true;
		}
	}
}