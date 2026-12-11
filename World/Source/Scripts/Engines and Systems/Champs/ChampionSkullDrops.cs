using System;
using Server.Mobiles;

namespace Server.Items
{
	// Drop rule for the champion skull: every elite — the 21 named bosses, the 25
	// Magical Prison escapees and the champion spawn champions — drops one
	// "skull of summoning" on death, every time.
	//
	// The carrier test is MobileUtilities.IsElite, the same registry that drives
	// the "(elite)" name tag and the Fragment of Infinity drop rule, so all three
	// always cover exactly the same creatures. Bosses that replace their corpse
	// with a reward chest route their skull into that chest from their own
	// OnBeforeDeath (BlackGateDemon does this next to its fragment roll).
	public static class ChampionSkullDrops
	{
		// OnKilledBy fires once per looter, so remember the last corpse we rolled
		// for and never put more than one skull into the same kill.
		private static int m_HandledCorpse;

		public static void Initialize()
		{
			EventSink.OnKilledBy += new OnKilledByEventHandler( OnKilledBy );
		}

		// Shared drop used by corpse drops and by the bosses that replace their
		// corpse with a reward chest (BlackGateDemon).
		public static void TryDrop( BaseCreature bc, Container destination )
		{
			if ( bc == null || !MobileUtilities.IsElite( bc ) )
				return;

			Drop( destination );
		}

		// Drops without the carrier test, for callers that already know the
		// container belongs to one of the bosses (BlackGateDemon's chest).
		public static void Drop( Container destination )
		{
			if ( destination == null || destination.Deleted )
				return;

			destination.DropItem( new ChampionSkull() );
		}

		private static void OnKilledBy( OnKilledByArgs e )
		{
			BaseCreature bc = e.Killed as BaseCreature;

			if ( bc == null || !MobileUtilities.IsElite( bc ) )
				return;

			// These leave a reward chest instead of a corpse; their own
			// OnBeforeDeath routes the skull into that chest.
			if ( bc.DeleteCorpseOnDeath )
				return;

			Container corpse = e.Corpse;

			if ( corpse == null || corpse.Deleted )
				return;

			int serial = corpse.Serial.Value;

			if ( serial == m_HandledCorpse )
				return;

			m_HandledCorpse = serial;

			Drop( corpse );
		}
	}
}
