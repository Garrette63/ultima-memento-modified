using System; 
using System.Collections; 
using Server.Misc; 
using Server.Items; 
using Server.Mobiles; 
using Server.Network;
using Server.Regions;
using System.Collections.Generic;
using Server.ContextMenus;

namespace Server.Mobiles 
{
	[CorpseName( "a henchman corpse" )] 
	public class HenchmanMonster : BaseCreature
	{
		private DateTime m_Healing;
		public DateTime Healing{ get{ return m_Healing; } set{ m_Healing = value; } }

		private DateTime m_NextMorale;
		public DateTime NextMorale{ get{ return m_NextMorale; } set{ m_NextMorale = value; } }

		// Skill-based regeneration for creature henchmen, who cannot wear
		// gear: one point in hits, stamina and mana per ten skill starting
		// at 30, capped at ten.
		private int m_SkillRegenBonus;
		public int SkillRegenBonus{ get{ return m_SkillRegenBonus; } }

		[Constructable] 
		public HenchmanMonster( int myBody, int nMounted, double nSkills, int nStats, int nType, int nSound ) : base( AIType.AI_Melee, FightMode.Closest, 10, 1, 0.2, 0.4 )
		{
			Name = "henchman";
			Body = myBody;
			BaseSoundID = nSound;

			// The real-time clock reads this as the next minute the henchman
			// has to pay for.
			m_NextMorale = (DateTime.Now + TimeSpan.FromSeconds( 60 ));

			if ( nType == 3 )
			{
				AI = AIType.AI_Mage;
				RangeFight = 7;
				AddItem( new WizardStaff() );
			}
			else if ( nType == 2 )
			{
				AI = AIType.AI_Archer;
				RangeFight = 7;
				AddItem( new Bow() );
			}

			ApplyOwnerStats( nSkills, nStats );

			ControlSlots = 1;

			SetDamageType( ResistanceType.Physical, 40 );
			SetDamageType( ResistanceType.Fire, 10 );
			SetDamageType( ResistanceType.Cold, 10 );
			SetDamageType( ResistanceType.Poison, 10 );
			SetDamageType( ResistanceType.Energy, 10 );

			if ( nMounted > 0 )
			{
				ActiveSpeed = 0.1;
				PassiveSpeed = 0.2;
			}
		}

		// Everything a creature henchman takes from its owner: the role stat
		// block plus half of the owner's best non-secondary skill, the nStats
		// resistance values plus a fifth of that skill (both capped at 70),
		// VirtualArmor, the nStats damage range and the class skills. The
		// constructor seeds a fresh henchman with it and RefreshFromOwner
		// re-runs it for the information gump.
		private void ApplyOwnerStats( double nSkills, int nStats )
		{
			bool mage = ( AI == AIType.AI_Mage );
			bool archer = ( AI == AIType.AI_Archer );

			int nStr = 100;
			int nDex = 100;
			int nInt = 50;
			int nArmor = (int)(nStats / 4);
			int nProtect = (int)(nStats / 2);
			int nDamage = (int)(nStats / 10);

			if ( mage )
			{
				nDex = 50;
				nInt = 100;
				nArmor = (int)(nStats / 6);
				nProtect = (int)(nStats / 4);
				nDamage = (int)(nStats / 7);
			}
			else if ( archer )
			{
				nArmor = (int)(nStats / 5);
				nProtect = (int)(nStats / 3);
			}

			// Creature henchmen cannot be customized or equipped, so they take a
			// share of their owner's training instead: half of nSkills goes to
			// the stats, a fifth of it (20%) to the resistances. nSkills is the
			// owner's highest non-secondary skill (see HenchmanFunctions).
			int nSkillBonus = (int)( nSkills / 2 );
			int nResistBonus = (int)( nSkills / 5 );

			// Creature henchmen cannot wear gear, so their regeneration scales
			// directly from the same skill the rest of their stats use: one
			// point in each pool per ten skill starting at 30, capped at 10.
			int nRegenBonus = 1 + (int)( ( nSkills - 30.0 ) / 10.0 );

			if ( nRegenBonus < 1 ){ nRegenBonus = 1; } else if ( nRegenBonus > 10 ){ nRegenBonus = 10; }

			m_SkillRegenBonus = nRegenBonus;

			if ( nArmor > 70 ){ nArmor = 70; }
			if ( nProtect > 70 ){ nProtect = 70; }

			// The resist bonus is added after the 70 caps so it stacks directly
			// on what the str/dex/int total already gives, then the total is
			// clamped again: no creature henchman resistance exceeds 70.
			// GetMaxResistance repeats the cap on every later recalculation.
			nStr = nStr + nSkillBonus;
			nDex = nDex + nSkillBonus;
			nInt = nInt + nSkillBonus;
			nArmor = nArmor + nResistBonus;
			nProtect = nProtect + nResistBonus;

			if ( nArmor > 70 ){ nArmor = 70; }
			if ( nProtect > 70 ){ nProtect = 70; }

			SetStr( nStr );
			SetDex( nDex );
			SetInt( nInt );

			// The pools follow the shared S_PlayerLevelMod multiplier, the same
			// one a player's hit point, stamina and mana pools use.
			SetHits( MyServerSettings.HenchmanLevelMod( nStr ) );
			SetStam( MyServerSettings.HenchmanLevelMod( nDex ) );
			SetMana( MyServerSettings.HenchmanLevelMod( nInt ) );

			SetDamage( (int)(nDamage/2), nDamage );

			VirtualArmor = (int)(nStats / 5);

			SetResistance( ResistanceType.Physical, nProtect );
			SetResistance( ResistanceType.Fire, nArmor );
			SetResistance( ResistanceType.Cold, nArmor );
			SetResistance( ResistanceType.Poison, nArmor );
			SetResistance( ResistanceType.Energy, nArmor );

			if ( mage )
			{
				SetSkill(SkillName.FistFighting, nSkills );
				SetSkill(SkillName.Marksmanship, nSkills );
				SetSkill(SkillName.Focus, nSkills );
				SetSkill(SkillName.MagicResist, nSkills );
				SetSkill(SkillName.Tactics, nSkills );
				SetSkill(SkillName.Parry, nSkills );
				SetSkill(SkillName.Anatomy, nSkills );
				SetSkill(SkillName.Magery, nSkills );
				SetSkill(SkillName.Psychology, nSkills );
				SetSkill(SkillName.Poisoning, nSkills );
				SetSkill(SkillName.Meditation, nSkills );
				SetSkill(SkillName.Healing, nSkills );
			}
			else if ( archer )
			{
				SetSkill(SkillName.FistFighting, nSkills );
				SetSkill(SkillName.Focus, nSkills );
				SetSkill(SkillName.MagicResist, nSkills );
				SetSkill(SkillName.Tactics, nSkills );
				SetSkill(SkillName.Anatomy, nSkills );
				SetSkill(SkillName.Marksmanship, nSkills );
				SetSkill(SkillName.Healing, nSkills );
			}
			else
			{
				SetSkill(SkillName.FistFighting, nSkills );
				SetSkill(SkillName.Focus, nSkills );
				SetSkill(SkillName.MagicResist, nSkills );
				SetSkill(SkillName.Tactics, nSkills );
				SetSkill(SkillName.Parry, nSkills );
				SetSkill(SkillName.Anatomy, nSkills );
				SetSkill(SkillName.Healing, nSkills );
			}
		}

		// Called by HenchmanFunctions.RefreshFromOwner when the information
		// gump opens. Stats, resistances and skills are re-applied from the
		// owner, but the current hit point, stamina and mana pools are kept,
		// so opening the gump can never heal the henchman.
		public void RefreshFromOwner( double nSkills, int nStats )
		{
			int nHits = Hits;
			int nStam = Stam;
			int nMana = Mana;

			ApplyOwnerStats( nSkills, nStats );

			Hits = nHits;
			Stam = nStam;
			Mana = nMana;
		}

        public override void OnSpeech( SpeechEventArgs e )
        {
            if (!e.Handled && Insensitive.Equals(e.Speech, "report"))
            {
                HenchmanFunctions.ReportStatus(this, e.Mobile);
            }
            base.OnSpeech(e);
        }

		public override void GetContextMenuEntries( Mobile from, List<ContextMenuEntry> list )
		{
			base.GetContextMenuEntries( from, list );

			if ( from != null && ControlMaster == from )
				list.Add( new HenchmanInfoEntry( from, this ) );
		}

		public override bool ClickTitle{ get{ return false; } }
		public override bool ShowFameTitle{ get{ return false; } }
		public override bool AlwaysAttackable{ get{ return true; } }
		public override bool ReacquireOnMovement{ get{ return true; } }
		public override bool InitialInnocent{ get{ return true; } }
		public override bool DeleteOnRelease{ get{ return true; } }
		public override bool DeleteCorpseOnDeath{ get{ return true; } }
		public override bool IsDispellable { get { return false; } }
		public override bool IsBondable{ get{ return false; } }

		// Hired henchmen are not pets: they never earn experience, so they
		// never level up or auto-bond at level 3 the way a tamed creature does.
		public override bool JakoExpIsEnabled{ get{ return false; } }

		// Keep the henchman's war-mode stance in sync with its owner, and in
		// war mode whenever it has a live combat target.
		public override void OnThink()
		{
			base.OnThink();
			HenchmanFunctions.MirrorWarMode( this );
			HenchmanFunctions.KeepFormation( this );
		}

		public override bool CanBeRenamedBy( Mobile from ){ return false; }

		// Creature henchmen keep the same 70 resistance ceiling as the human
		// henchmen. The constructor already clamps its own seeds, and this
		// override clamps the total on every recalculation (equipment, stat
		// mods, resist effects), so no bonus can lift a resistance past 70.
		public override int GetMaxResistance( ResistanceType type )
		{
			return 70;
		}

		// Creature deeds keep their serial like the human ones, and this is also
		// the path the shard-restart clean-up takes, so make sure the deed does
		// not keep pointing at the deleted mobile.
		public override void OnDelete()
		{
			HenchmanFunctions.StopBandageTimer( this );
			Server.Gumps.HenchmanCustomizeGump.CloseFor( ControlMaster );
			HenchmanFunctions.StampDeed( this );
			HenchmanFunctions.ClearDeedSerial( this );
			base.OnDelete();
		}

		public override void OnGaveMeleeAttack( Mobile defender )
		{
			HenchmanFunctions.OnGaveAttack( this );
		}

        public override void OnDamagedBySpell(Mobile attacker)
        {
            base.OnDamagedBySpell(attacker);
			HenchmanFunctions.OnSpellAttack( this );
        }

		public override void OnGotMeleeAttack( Mobile defender )
		{
			HenchmanFunctions.OnGotAttack( this );
		}

		public override bool OnBeforeDeath()
		{
			HenchmanFunctions.OnDead( this );
			if ( !base.OnBeforeDeath() )
				return false;

			return true;
		}

		public override bool OnDragDrop( Mobile from, Item dropped )
		{
			HenchmanFunctions.OnGive( from, dropped, this );
			return base.OnDragDrop( from, dropped );
		}

		public HenchmanMonster( Serial serial ) : base( serial ) 
		{ 
		} 

		public override void Serialize( GenericWriter writer ) 
		{ 
			base.Serialize( writer ); 
			writer.Write( (int) 0 ); // version
			Loyalty = 100;
		} 

		public override void Deserialize( GenericReader reader ) 
		{ 
			base.Deserialize( reader ); 
			int version = reader.ReadInt();
			Timer.DelayCall( TimeSpan.FromSeconds( 5.0 ), new TimerCallback( Delete ) );
		} 
	} 
}   