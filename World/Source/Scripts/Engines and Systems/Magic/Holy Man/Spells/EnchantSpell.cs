using System;
using System.Collections;
using Server.Items;
using Server.Targeting;

namespace Server.Spells.HolyMan
{
	public class EnchantSpell : HolyManSpell
    {
        public static readonly SpellInfo SpellInfo = new SpellInfo(
            new SpellDefinition
            {
                SpellID = 772,
                IconGraphic = 0x967,
                Name = "Enchant",
                PowerWords = "Fascinare",
				Description = "Temporarily imbues a weapon with holy powers.",
                ManaCost = 45,
                TithingCost = 180,
                MinSkill = 90,
                TargetType = TargetFlags.Beneficial
            },
			266,
			9040
        );

		public override TimeSpan CastDelayBase { get { return TimeSpan.FromSeconds( 3 ); } }
		public override int RequiredTithing{ get{ return SpellInfo.SpellDefinition.TithingCost; } }
		public override double RequiredSkill{ get{ return SpellInfo.SpellDefinition.MinSkill; } }
		public override int RequiredMana{ get{ return SpellInfo.SpellDefinition.ManaCost; } }

        public EnchantSpell(Mobile caster, Item scroll) : base(caster, scroll, SpellInfo)
        {
        }

		public override void OnCast()
		{
			Caster.Target = new InternalTarget( this );
		}

        public void Target( object o )
        {
			if ( o is BaseWeapon )
			{
				BaseWeapon weapon = (BaseWeapon)o;

				if ( Caster.Backpack.FindItemByType( typeof ( EnchantSpellStone ) ) != null )
				{
					DoFizzle();
					Caster.SendLocalizedMessage(1005559); // This spell is already in effect.
				}
				else if (!Caster.CanSee(weapon))
				{
					Caster.SendLocalizedMessage(500237); // Target can not be seen.
				}
				else if (!Caster.CanBeginAction(typeof(EnchantSpell)))
				{
					Caster.SendLocalizedMessage(1005559); // This spell is already in effect.
				}
				else if ( !weapon.IsChildOf( Caster.Backpack ) )
				{
					Caster.SendMessage( "The weapon must be in your pack to enchant." );
				}
				else if (CheckSequence())
				{
					EnchantSpellStone orb = new EnchantSpellStone();
					Caster.AddToBackpack( orb );

					string name = weapon.Name;
					bool nameImplicit = string.IsNullOrEmpty( name );

					if ( nameImplicit )
					{
						weapon.SyncName();
						name = weapon.Name;
					}

					// A name SyncName just supplied is a fallback, not a player name.
					nameImplicit = nameImplicit || weapon.NameWasSynced;

					string caption = weapon.ColorText1;

					if ( string.IsNullOrEmpty( caption ) || caption.Trim().Length == 0 )
						caption = null;

					orb.EnchantOwner = Caster;
					orb.EnchantSerial = weapon.Serial;
					orb.EnchantName = name;
					orb.EnchantNameImplicit = nameImplicit;
					orb.EnchantCaption = caption;
					orb.EnchantDmg = weapon.Attributes.WeaponDamage;
					orb.EnchantHue = weapon.Hue;
					orb.EnchantSlayer1 = weapon.Slayer;
					orb.EnchantSlayer2 = weapon.Slayer2;

					// The enchanted name is temporary, but Arty.setArtifact must not
					// undo it while the spell runs, so flag it renamed for the
					// duration. Set before the caption/name change so a row created
					// here keeps the pre-enchant name and caption. A non-artefact is
					// never touched by setArtifact and needs no row of its own.
					if ( weapon.ArtifactLevel > ArtifactLevel.None )
						TransmogrifyRegistry.SetRenamed( weapon, true );

					if ( caption != null )
						weapon.ColorText1 = null;

					weapon.Name = ( name ?? "" ) + " [enchanted]";
					weapon.Hue = 0x9C4;
					weapon.Attributes.WeaponDamage += 50;
					weapon.Slayer = SlayerName.Silver;
					weapon.Slayer2 = SlayerName.Exorcism;

					Caster.FixedParticles( 0x375A, 9, 20, 5027, EffectLayer.Waist );
					Caster.PlaySound( 0x1F7 );

					int val = (int)Caster.Skills[SkillName.Healing].Value;

					if (val > 100)
						val = 100;

					new InternalTimer( Caster, TimeSpan.FromMinutes( val ) ).Start();

					BuffInfo.RemoveBuff( Caster, BuffIcon.Enchant );
					BuffInfo.AddBuff( Caster, new BuffInfo( BuffIcon.Enchant, 1063542, TimeSpan.FromMinutes( val ), Caster ) );
				}
			}
			else
			{
				Caster.SendMessage( "You can only enchant weapons with this spell." );
			}
            FinishSequence();
        }

        private class InternalTarget : Target
        {
            private EnchantSpell m_Owner;

            public InternalTarget( EnchantSpell owner ) : base(12, false, TargetFlags.None)
            {
                m_Owner = owner;
            }

            protected override void OnTarget(Mobile from, object o)
            {
                if (o is BaseWeapon)
                {
                    m_Owner.Target( (BaseWeapon)o );
                }
                else
                {
                    from.SendMessage("That cannot be enchanted.");
                }
            }

            protected override void OnTargetFinish(Mobile from)
            {
                m_Owner.FinishSequence();
            }
        }

		private class InternalTimer : Timer
		{
			private Mobile m_m;
			private DateTime m_Expire;

			public InternalTimer( Mobile Caster, TimeSpan duration ) : base( TimeSpan.Zero, TimeSpan.FromSeconds( 0.1 ) )
			{
				m_m = Caster;
				m_Expire = DateTime.Now + duration;
			}

			protected override void OnTick()
			{
				try
				{
					if ( DateTime.Now >= m_Expire )
					{
						EndEffects( m_m );
						Stop();
					}
				}
				catch ( Exception ex )
				{
					Console.WriteLine( "[Enchant] ending the effect failed: {0}", ex );
				}
			}
		}

		public static void EndEffects( Mobile m )
		{
			try
			{
				int serial = 0;
				string name = "";
				bool nameImplicit = false;
				string caption = null;
				int hue = 0;
				int dmg = 0;
				SlayerName slayer1 = SlayerName.None;
				SlayerName slayer2 = SlayerName.None;

				// Work from a snapshot: the orbs are deleted below, and the rename
				// helpers can briefly construct a template item to compare names,
				// both of which change World.Items while it would be enumerated.
				ArrayList all = new ArrayList( World.Items.Values );
				ArrayList targets = new ArrayList();
				foreach ( Item item in all )
				{
					if ( item is EnchantSpellStone )
					{
						EnchantSpellStone orb = (EnchantSpellStone)item;
						if ( ( orb.EnchantOwner == m && m != null ) || m == null )
						{
							serial = orb.EnchantSerial;
							name = orb.EnchantName;
							nameImplicit = orb.EnchantNameImplicit;
							caption = orb.EnchantCaption;
							hue = orb.EnchantHue;
							dmg = orb.EnchantDmg;
							slayer1 = orb.EnchantSlayer1;
							slayer2 = orb.EnchantSlayer2;
							targets.Add( item );
						}
					}
				}

				for ( int i = 0; i < targets.Count; ++i )
				{
					Item item = ( Item )targets[ i ];
					item.Delete();
				}

				string enchantedName = ( name ?? "" ) + " [enchanted]";

				foreach ( Item item in all )
				{
					if ( !item.Deleted && item.Serial == serial && item is BaseWeapon )
					{
						BaseWeapon w = (BaseWeapon)item;

						// The buff always comes off, even if the weapon's name was
						// replaced while the spell ran.
						w.Hue = hue;
						w.Attributes.WeaponDamage = dmg;
						w.Slayer = slayer1;
						w.Slayer2 = slayer2;

						// Put the name and caption back only while the weapon still
						// wears the name this spell wrote. If the player replaced it
						// in the meantime, the newer name (with the rename flag and
						// caption its own tool set) stays.
						if ( string.Equals( w.Name, enchantedName, StringComparison.Ordinal ) )
							TransmogrifyRegistry.RestoreTemporaryName( w, name, nameImplicit, caption );
					}
				}

				if ( m != null )
				{
					m.PlaySound( 0x1F8 );
					BuffInfo.RemoveBuff( m, BuffIcon.Enchant );
				}
			}
			catch ( Exception ex )
			{
				Console.WriteLine( "[Enchant] ending the effect failed: {0}", ex );
			}
		}
    }
}

namespace Server.Items
{
	public class EnchantSpellStone : Item
	{
		[Constructable]
		public EnchantSpellStone() : base( 0x3199 )
		{
			Weight = 1.0;
			Movable = false;
			Hue = 0x9C4;
			Name = "Holy Enchantment Orb";
			LootType = LootType.Blessed;
		}

		public override bool DisplayLootType{ get{ return false; } }

		public EnchantSpellStone( Serial serial ) : base( serial )
		{
		}

		public override void Serialize( GenericWriter writer )
		{
			base.Serialize( writer );
			writer.Write( (int)2 ); // version

			writer.Write( (Mobile)EnchantOwner );
			writer.Write( EnchantSerial );
			writer.Write( EnchantName );
			writer.Write( EnchantDmg );
			writer.Write( EnchantHue );
			writer.Write( (int)EnchantSlayer1 );
			writer.Write( (int)EnchantSlayer2 );

			// Version 2: whether the saved name was only a SyncName fallback,
			// and the authored ColorText1 caption the enchant cleared.
			writer.Write( EnchantNameImplicit );
			writer.Write( EnchantCaption );
		}

		public override void Deserialize( GenericReader reader )
		{
			base.Deserialize( reader );
			int version = reader.ReadInt();

			EnchantOwner = reader.ReadMobile();
			EnchantSerial = reader.ReadInt();
			EnchantName = reader.ReadString();
			EnchantDmg = reader.ReadInt();
			EnchantHue = reader.ReadInt();
			EnchantSlayer1 = (SlayerName)reader.ReadInt();
			EnchantSlayer2 = (SlayerName)reader.ReadInt();

			if ( version >= 2 )
			{
				EnchantNameImplicit = reader.ReadBool();
				EnchantCaption = reader.ReadString();
			}

			RunTime thisTimer = new RunTime( this ); 
			thisTimer.Start();
		}

		public class RunTime : Timer 
		{ 
			public RunTime( Item task ) : base( TimeSpan.FromSeconds( 10.0 ) )
			{ 
				Priority = TimerPriority.OneSecond; 
			} 

			protected override void OnTick() 
			{
				try
				{
					Server.Spells.HolyMan.EnchantSpell.EndEffects( null );
				}
				catch ( Exception ex )
				{
					Console.WriteLine( "[Enchant] post-load cleanup failed: {0}", ex );
				}
			} 
		}

		public Mobile EnchantOwner;
		[CommandProperty( AccessLevel.GameMaster )]
		public Mobile Enchant_Owner { get{ return EnchantOwner; } set{ EnchantOwner = value; } }

		public int EnchantSerial;
		[CommandProperty( AccessLevel.GameMaster )]
		public int Enchant_Serial { get{ return EnchantSerial; } set{ EnchantSerial = value; } }

		public string EnchantName;
		[CommandProperty( AccessLevel.GameMaster )]
		public string Enchant_Name { get{ return EnchantName; } set{ EnchantName = value; } }

		// True when EnchantName was only SyncName's fallback label (tiledata/cliloc),
		// not a name the weapon itself owned.
		public bool EnchantNameImplicit;
		[CommandProperty( AccessLevel.GameMaster )]
		public bool Enchant_NameImplicit { get{ return EnchantNameImplicit; } set{ EnchantNameImplicit = value; } }

		// The authored ColorText1 caption the enchant cleared, restored on EndEffects.
		public string EnchantCaption;
		[CommandProperty( AccessLevel.GameMaster )]
		public string Enchant_Caption { get{ return EnchantCaption; } set{ EnchantCaption = value; } }

		public int EnchantDmg;
		[CommandProperty( AccessLevel.GameMaster )]
		public int Enchant_Dmg { get{ return EnchantDmg; } set{ EnchantDmg = value; } }

		public int EnchantHue;
		[CommandProperty( AccessLevel.GameMaster )]
		public int Enchant_Hue { get{ return EnchantHue; } set{ EnchantHue = value; } }

		public SlayerName EnchantSlayer1;
		[CommandProperty( AccessLevel.GameMaster )]
		public SlayerName Enchant_Slayer1{ get{ return EnchantSlayer1; } set{ EnchantSlayer1 = value; InvalidateProperties(); } }

		public SlayerName EnchantSlayer2;
		[CommandProperty( AccessLevel.GameMaster )]
		public SlayerName Enchant_Slayer2{ get{ return EnchantSlayer2; } set{ EnchantSlayer2 = value; InvalidateProperties(); } }
	}
}