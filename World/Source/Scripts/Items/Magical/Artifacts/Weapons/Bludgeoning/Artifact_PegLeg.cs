using System;
using Server;

namespace Server.Items
{
	public class Artifact_PegLeg : GiftClub
	{
		public override int InitMinHits{ get{ return 80; } }
		public override int InitMaxHits{ get{ return 160; } }

		[Constructable]
		public Artifact_PegLeg()
		{
			Name = "Rune Engraved Peg Leg";
			Hue = 237;
			AosElementDamages.Chaos = 100;
			WeaponAttributes.HitLightning = 40;
			WeaponAttributes.HitLowerDefend = 40;
			Attributes.RegenHits = 3;
			Attributes.AttackChance = 5;
			Attributes.WeaponSpeed = 30;
			Attributes.WeaponDamage = 50;
			ArtifactLevel = ArtifactLevel.StandardArtefact;
			Server.Misc.Arty.ArtySetup( this, 10, "" );
		}

		public Artifact_PegLeg( Serial serial ) : base( serial )
		{
		}

		public override void Serialize( GenericWriter writer )
		{
			base.Serialize( writer );
			writer.Write( (int) 0 ); // version
		}

		public override void Deserialize( GenericReader reader )
		{
			base.Deserialize( reader );
			int version = reader.ReadInt();
		}
	}
}
