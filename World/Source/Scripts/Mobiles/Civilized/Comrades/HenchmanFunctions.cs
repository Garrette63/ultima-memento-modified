using System;
using Server;
using System.Collections;
using Server.Misc;
using Server.Network;
using Server.Commands;
using Server.Commands.Generic;
using Server.Mobiles;
using Server.Accounting;
using Server.Regions;
using Server.Targeting;
using System.Collections.Generic;
using Server.Items;

namespace Server.Misc
{
    class HenchmanFunctions
    {
		// Set while equipment is being moved off a henchman so that the
		// OnItemRemoved hook does not treat our own stash operation as the
		// player taking an item back.
		private static Mobile m_StashingGear;

		// Set while saved equipment is being restored to a freshly summoned
		// henchman, so the normal equip restrictions/messages are not repeated.
		private static bool m_RestoringGear;

		// Set when a mage henchman accepts a weapon whose required skill is not
		// Marksmanship (e.g. a spell channelling sword): the weapon is only
		// carried, so the line is spoken after base.EquipItem succeeds.
		private static bool m_HandToHandWarning;

		public static bool RestoringGear{ get{ return m_RestoringGear; } }

		public static bool IsInRestRegion(Mobile from)
		{
			bool house = false;
			if ( from.Region is HouseRegion )
			    if (((HouseRegion)from.Region).House.IsOwner(from))
					house = true;
			
			if ( from.Region.GetLogoutDelay( from ) == TimeSpan.Zero || house ) 
				return true;

			return false;
		}

		public static void ForceSlow( Mobile m )
		{
			if ( m is HenchmanMonster || m is HenchmanArcher || m is HenchmanFighter || m is HenchmanWizard )
			{
				BaseCreature bc = (BaseCreature)m;
				IMount mount = m.Mount;
				if ( mount != null )
				{
					mount.Rider = null;
					BaseCreature horse = (BaseCreature)mount;
					horse.Delete();
				}
				bc.ActiveSpeed = 0.2;
				bc.PassiveSpeed = 0.4;
			}
		}

        // The spoken "report" command: the henchman announces its bandages
        // and paid time, then snaps onto its owner's exact tile when it has
        // drifted away (see SnapToOwner). The speaker is passed in so only
        // the owner's own command can move the henchman.
        public static void ReportStatus( Mobile henchman, Mobile from )
        {
            string time = ((int)(henchman.Fame/5)).ToString();
            string bandages = henchman.Hunger.ToString();
            if (henchman is HenchmanMonster)
                henchman.Say("Have " + bandages + " bandages. Will stay for " + time + " minutes.");
            else
                henchman.Say("I have " + bandages + " bandages. I will travel with thee for " + time + " minutes.");

            SnapToOwner( henchman, from );
        }

        // Snaps a hired henchman onto its owner's exact location after the
        // spoken "report" command. Only the henchman's owner can trigger it,
        // and only while the henchman is alive on the owner's map. The move
        // is skipped while the henchman is already within one tile of the
        // owner on every axis (X, Y and Z), so a henchman standing at normal
        // follow spacing, or a step above/below, is left where it is.
        public static void SnapToOwner( Mobile henchman, Mobile from )
        {
            if ( henchman == null || from == null || henchman.Deleted || from.Deleted )
                return;

            if ( !IsHiredHenchman( henchman ) || !henchman.Alive )
                return;

            BaseCreature bc = henchman as BaseCreature;

            if ( bc == null || bc.ControlMaster != from )
                return;

            if ( henchman.Map == null || henchman.Map == Map.Internal || henchman.Map != from.Map )
                return;

            if ( Math.Abs( henchman.X - from.X ) <= 1 && Math.Abs( henchman.Y - from.Y ) <= 1 && Math.Abs( henchman.Z - from.Z ) <= 1 )
                return;

            henchman.MoveToWorld( from.Location, from.Map );
        }

		public static void DismountHenchman( Mobile from )
		{
			if ( from is PlayerMobile )
			{
				PlayerMobile master = (PlayerMobile)from;
				List<Mobile> pets = master.AllFollowers;

				if ( pets.Count > 0 )
				{
					for ( int i = 0; i < pets.Count; ++i )
					{
						Mobile m = (Mobile)pets[i];

						if ( m is HenchmanMonster || m is HenchmanArcher || m is HenchmanFighter || m is HenchmanWizard || MyServerSettings.FastFriends( m ) )
						{
							BaseCreature bc = (BaseCreature)m;
							IMount mount = m.Mount;
							if ( mount != null )
							{
								mount.Rider = null;
								BaseCreature horse = (BaseCreature)mount;
								horse.Delete();
							}
							bc.ActiveSpeed = 0.2;
							bc.PassiveSpeed = 0.4;
						}
					}
				}
			}
		}

		public static void MountHenchman( Mobile from )
		{
			if ( from is PlayerMobile )
			{
				PlayerMobile master = (PlayerMobile)from;
				List<Mobile> pets = master.AllFollowers;

				if ( pets.Count > 0 )
				{
					for ( int i = 0; i < pets.Count; ++i )
					{
						Mobile m = (Mobile)pets[i];

						if ( m is HenchmanMonster || m is HenchmanArcher || m is HenchmanFighter || m is HenchmanWizard || MyServerSettings.FastFriends( m ) )
						{
							BaseCreature bc = (BaseCreature)m;
							IMount mount = m.Mount;

							// Creature henchmen (HenchmanMonster) and the fast-friend
							// mobiles never ride anything, they only get the speed.
							bool person = ( m is HenchmanArcher || m is HenchmanFighter || m is HenchmanWizard );

							if ( mount == null && person )
							{
								int nMounted = GetHenchMount( m );

								if ( !HenchMount.IsNone( nMounted ) )
									HenchMount.CreateMount( m, nMounted );
							}

							// Riding nothing (the "None" choice) must not slide the
							// henchman along at mounted speed, so a human henchman
							// only speeds up once it actually has a mount.
							if ( !person || m.Mount != null )
							{
								bc.ActiveSpeed = 0.1;
								bc.PassiveSpeed = 0.2;
							}
						}
					}
				}
			}
		}

		// The mount chosen in the henchman customization menu is stored on the
		// summoning deed (HenchmanItem.HenchMount) and defaults to the horse.
		public static int GetHenchMount( Mobile henchman )
		{
			HenchmanItem deed = FindDeed( henchman );

			if ( deed == null || deed.Deleted )
				return (int) HenchMountType.Horse;

			return HenchMount.Clamp( deed.HenchMount );
		}

		// Swaps the mount of a henchman that is mounted right now. A henchman
		// that is on foot keeps the deed value and picks it up the next time
		// MountHenchman runs. Choosing "None" dismounts and slows the henchman
		// straight away instead of building a mount nobody rides.
		public static void RemountHenchman( Mobile henchman, int mount )
		{
			if ( henchman == null || henchman.Deleted || !henchman.Alive || henchman.Mount == null )
				return;

			if ( !( henchman is HenchmanArcher || henchman is HenchmanFighter || henchman is HenchmanWizard ) )
				return;

			IMount oldMount = henchman.Mount;

			oldMount.Rider = null;

			BaseCreature oldCreature = oldMount as BaseCreature;

			if ( oldCreature != null && !oldCreature.Deleted )
				oldCreature.Delete();

			BaseCreature bc = (BaseCreature)henchman;

			if ( HenchMount.IsNone( mount ) )
			{
				bc.ActiveSpeed = 0.2;
				bc.PassiveSpeed = 0.4;
				return;
			}

			HenchMount.CreateMount( henchman, mount );

			bc.ActiveSpeed = 0.1;
			bc.PassiveSpeed = 0.2;
		}


		// The human henchmen are the fighter, archer and wizard. The creature
		// henchman (HenchmanMonster) is a beast and keeps the animation rules
		// every other pet uses.
		public static bool IsHumanHenchman( Mobile m )
		{
			return m is HenchmanFighter || m is HenchmanArcher || m is HenchmanWizard;
		}

		// The three speeds a player can move at and the animation a human
		// henchman uses for each:
		//   slowest - walking on foot:            walk, mounted or on foot
		//   middle  - running on foot or mounted walking:
		//                                        run on foot, walk mounted
		//   fastest - running mounted:            run, mounted or on foot
		// A player on foot can reach the mounted speeds without a horse: Boots
		// of Hermes, Sprinters Sandals, a monster race's Hiking Boots and the
		// speed spells all mark the player through FastPlayer, the same test
		// PlayerMobile.ComputeMovementSpeed uses to hand out the mounted step
		// times (and that AnimalTrainer.IsBeingFast uses to mount henchmen),
		// so those count as mounted speed here too.
		// The owner's Direction carries Direction.Running on run steps (the
		// same flag ComputeMovementSpeed reads) and the mounted-speed flag is
		// Mounted or FastPlayer, so the two pick the tier: 0 slowest, 1
		// middle, 2 fastest. True means the henchman's step should carry
		// Direction.Running so clients play the run animation.
		public static bool UsesRunAnimation( Mobile henchman )
		{
			if ( !IsHumanHenchman( henchman ) )
				return false;

			BaseCreature bc = henchman as BaseCreature;
			Mobile owner = ( bc == null ? null : bc.ControlMaster );

			if ( owner == null || owner.Deleted )
				return false;

			bool mountedSpeed = owner.Mounted || FastPlayer.IsActive( owner );

			int speed = ( mountedSpeed ? 1 : 0 ) + ( ( ( owner.Direction & Direction.Running ) != 0 ) ? 1 : 0 );

			if ( speed == 2 )
				return true;

			if ( speed == 1 )
				return !henchman.Mounted;

			return false;
		}

		// The hired henchmen follow their owner's war-mode stance. They are also
		// always in war mode while they have a live combat target, even when the
		// owner is at peace.
		public static bool IsHiredHenchman( Mobile m )
		{
			return m is HenchmanFighter || m is HenchmanArcher || m is HenchmanWizard || m is HenchmanMonster;
		}

		// The side a blocked hired henchman turns to when its step is refused
		// (BaseAI.DoMoveImpl's blocked-step fallback): a fixed side per
		// henchman instead of the 60/40 random roll every other mobile uses, so
		// a follower stopped by its partner steps around to the same side each
		// time instead of wiggling side to side. Serial parity gives the two
		// henchmen opposite handedness. Everything else keeps the roll.
		// While following/guarding/coming an owner without combat, the two 45
		// degree turns are first checked for passability and the passable one
		// closer to the follow target wins; this stops a wall-side fixed turn
		// from repeatedly kicking a follower into the adjacent walled lane and
		// the path detour bringing it back (the two-wide hallway zigzag). Ties
		// or blocked sides fall back to the serial side.
		public static int BlockedStepOffset( Mobile m, Direction d )
		{
			if ( m == null || !IsHiredHenchman( m ) )
				return ( Utility.RandomDouble() >= 0.6 ? 1 : -1 );

			int side = ( ( m.Serial.Value & 1 ) == 0 ? 1 : -1 );

			BaseCreature bc = m as BaseCreature;

			if ( bc == null || IsFighting( bc ) )
				return side;

			if ( bc.ControlOrder != OrderType.Guard && bc.ControlOrder != OrderType.Follow && bc.ControlOrder != OrderType.Come )
				return side;

			Mobile goal = ( bc.ControlOrder == OrderType.Follow && bc.ControlTarget != null ) ? bc.ControlTarget : bc.ControlMaster;

			if ( goal == null || goal.Deleted || goal.Map != bc.Map )
				return side;

			Direction dd = d & Direction.Mask;
			Direction clockwise = (Direction)( ( (int)dd + 1 ) & 7 );
			Direction counter = (Direction)( ( (int)dd + 7 ) & 7 );

			int x1 = m.X, y1 = m.Y, z1 = m.Z;
			Server.Movement.Movement.Offset( clockwise, ref x1, ref y1 );
			bool cwOk = m.CheckMovement( clockwise, out z1 ) && !HenchmanBlocksPathTile( m, m.Map, x1, y1, z1 );

			int x2 = m.X, y2 = m.Y, z2 = m.Z;
			Server.Movement.Movement.Offset( counter, ref x2, ref y2 );
			bool ccwOk = m.CheckMovement( counter, out z2 ) && !HenchmanBlocksPathTile( m, m.Map, x2, y2, z2 );

			if ( cwOk && ccwOk )
			{
				int gx = goal.X, gy = goal.Y;
				int dx1 = x1 - gx, dy1 = y1 - gy;
				int dx2 = x2 - gx, dy2 = y2 - gy;
				int dist1 = dx1 * dx1 + dy1 * dy1;
				int dist2 = dx2 * dx2 + dy2 * dy2;

				if ( dist1 < dist2 )
					return 1;

				if ( dist2 < dist1 )
					return -1;

				return side;
			}

			if ( cwOk )
				return 1;

			if ( ccwOk )
				return -1;

			return side;
		}

		public static void MirrorWarMode( Mobile m )
		{
			if ( IsHiredHenchman( m ) )
				SetWarMode( m, false );
		}

		public static void SetWarMode( Mobile m, bool combat )
		{
			BaseCreature bc = m as BaseCreature;

			if ( bc == null || !IsHiredHenchman( bc ) )
			{
				m.Warmode = combat;
				return;
			}

			Mobile owner = bc.ControlMaster;
			Mobile foe = bc.Combatant;
			Mobile target = bc.ControlTarget;

			bool fighting = combat
				|| ( foe != null && !foe.Deleted && foe.Alive && !foe.IsDeadBondedPet && foe.Map == bc.Map )
				|| ( bc.ControlOrder == OrderType.Attack && target != null && !target.Deleted && target.Alive && !target.IsDeadBondedPet && target.Map == bc.Map );

			bc.Warmode = fighting || ( owner != null && !owner.Deleted && owner.Warmode );
		}

		// A hired henchman may not walk onto the tile another hired henchman of
		// the same owner is standing on while neither is fighting: the mover's
		// blocked-step handling then turns it aside instead of shoving through
		// its partner. Both must be hired henchmen (fighter, archer, wizard or
		// creature) of the same owner and alive, and neither may have a live
		// combatant or a live Attack target. During a fight the ordinary shove
		// rules stay in force so both can still reach the target, and the
		// owner, other followers, summons and monsters are never blocked by
		// this rule.
		public static bool HenchmenBlockTiles( Mobile occupant, Mobile mover )
		{
			if ( !IsHiredHenchman( occupant ) || !IsHiredHenchman( mover ) )
				return false;

			BaseCreature guard = occupant as BaseCreature;
			BaseCreature walker = mover as BaseCreature;

			if ( guard == null || walker == null || guard.Deleted || walker.Deleted || !guard.Alive || !walker.Alive )
				return false;

			if ( guard.ControlMaster == null || guard.ControlMaster != walker.ControlMaster )
				return false;

			if ( IsFighting( guard ) || IsFighting( walker ) )
				return false;

			return true;
		}

		// "In combat" for the block above: a live combatant, or an Attack order
		// with a live target - the same test SetWarMode uses for its war-mode
		// decision.
		private static bool IsFighting( BaseCreature bc )
		{
			Mobile foe = bc.Combatant;

			if ( foe != null && !foe.Deleted && foe.Alive && !foe.IsDeadBondedPet && foe.Map == bc.Map )
				return true;

			Mobile target = bc.ControlTarget;

			return bc.ControlOrder == OrderType.Attack && target != null && !target.Deleted && target.Alive && !target.IsDeadBondedPet && target.Map == bc.Map;
		}

		// Pathfinding side of the same rule (#363). MovementPath/A* ignores
		// mobiles, so a route for a hired henchman would be planned straight
		// through its partner's tile, refused at runtime by
		// HenchmenBlockTiles, and the blocked-step fallback/repath could loop
		// (seen with a door tile next to the partner). While MovementPath is
		// searching (MovementImpl.AvoidHenchmen), the destination tile counts
		// as impassable when another same-owner non-fighting hired henchman
		// stands on it. The runtime block itself stays in
		// BaseCreature.OnMoveOver.
		public static bool HenchmanBlocksPathTile( Mobile mover, Map map, int x, int y, int z )
		{
			if ( map == null || !IsHiredHenchman( mover ) )
				return false;

			Sector sector = map.GetSector( x, y );

			if ( sector == null )
				return false;

			List<Mobile> mobiles = sector.Mobiles;

			for ( int i = 0; i < mobiles.Count; ++i )
			{
				Mobile occupant = mobiles[i];

				if ( occupant.X != x || occupant.Y != y || Math.Abs( occupant.Z - z ) >= 16 )
					continue;

				if ( HenchmenBlockTiles( occupant, mover ) )
					return true;
			}

			return false;
		}

		// How long the owner must have stood still before the formation rule
		// runs - the same one-second "has not moved" test ArcherAI uses.
		private static readonly TimeSpan m_StandStillDelay = TimeSpan.FromSeconds( 1.0 );

		// Hired henchmen stop within one tile of their owner and mobiles do not
		// block each other in this shard, so two of them can end up standing on
		// the same tile - and on the owner's tile - whenever the group comes to
		// a stop. The higher serial steps to a free tile that is still inside
		// the AI's stop radius (see BaseAI.WalkMobileRange), which keeps them
		// side by side without fighting the follow logic. Called from every
		// henchman's OnThink, before BaseAI.Obey walks it to the owner, and
		// only while the owner actually stands still - while the group walks
		// the escort AI re-walks the henchmen onto each other every step and
		// the side step would fight it for the same movement timer.
		public static void KeepFormation( Mobile henchman )
		{
			BaseCreature bc = henchman as BaseCreature;

			if ( bc == null || !IsHiredHenchman( bc ) || !bc.Controlled || bc.Deleted || !bc.Alive )
				return;

			Mobile owner = bc.ControlMaster;

			if ( owner == null || owner.Deleted || owner.Map != bc.Map )
				return;

			// Never shuffle a henchman that is busy fighting.
			if ( bc.Combatant != null || bc.ControlOrder == OrderType.Attack )
				return;

			// Only the escort orders walk a henchman back to its owner.
			if ( bc.ControlOrder != OrderType.Guard && bc.ControlOrder != OrderType.Follow && bc.ControlOrder != OrderType.Come )
				return;

			// Only once the owner has actually stopped. While the group walks,
			// the escort AI walks the henchmen back onto each other's tiles
			// every step, and a side step would fight it for the same movement
			// timer (DoMove pushes BaseAI.NextMove out by a full step), which
			// showed up as a shuffle at walking speed. Mobile.LastMoveTime is
			// stamped by every successful Move, and a second is longer than
			// every player step (walk 0.4 s, run 0.2 s, mounted 0.1-0.2 s), so
			// a still-moving client cannot trip this.
			if ( ( owner.LastMoveTime + m_StandStillDelay ) > DateTime.Now )
				return;

			// Only once the AI has parked it next to the owner (or teleported
			// it onto the owner's tile, see BaseAI.DoOrderFollow).
			if ( !owner.InRange( bc, 2 ) )
				return;

			List<Mobile> escorts = GetNearbyHenchmen( bc, owner );

			if ( !NeedsRoom( bc, owner, escorts ) )
				return;

			StepAside( bc, owner, escorts );
		}

		// The other hired henchmen of the same owner that are close enough to
		// share a tile with us; two tiles covers every legal step target.
		private static List<Mobile> GetNearbyHenchmen( BaseCreature henchman, Mobile owner )
		{
			List<Mobile> escorts = new List<Mobile>();
			IPooledEnumerable eable = henchman.GetMobilesInRange( 2 );

			try
			{
				foreach ( Mobile m in eable )
				{
					if ( m == henchman || !IsHiredHenchman( m ) )
						continue;

					BaseCreature escort = (BaseCreature)m;

					if ( escort.ControlMaster != owner || escort.Deleted || !escort.Alive || escort.Map != henchman.Map )
						continue;

					escorts.Add( m );
				}
			}
			finally
			{
				eable.Free();
			}

			return escorts;
		}

		// True when the henchman is standing inside the owner or sharing a tile
		// with another henchman. Only the higher serial steps away, so a pair
		// can never trade places on successive AI ticks.
		private static bool NeedsRoom( BaseCreature henchman, Mobile owner, List<Mobile> escorts )
		{
			if ( owner.X == henchman.X && owner.Y == henchman.Y && Math.Abs( owner.Z - henchman.Z ) < 16 )
				return true;

			for ( int i = 0; i < escorts.Count; ++i )
			{
				Mobile escort = escorts[i];

				if ( escort.X != henchman.X || escort.Y != henchman.Y || Math.Abs( escort.Z - henchman.Z ) >= 16 )
					continue;

				if ( henchman.Serial >= escort.Serial )
					return true;
			}

			return false;
		}

		// Preferred step order around the henchman: first the tile it is already
		// facing away from the owner, then the two sides, then the other three.
		private static readonly int[] m_FormationSteps = new int[] { 0, 1, 7, 2, 6, 3, 5, 4 };

		private static void StepAside( BaseCreature henchman, Mobile owner, List<Mobile> escorts )
		{
			if ( henchman.AIObject == null || henchman.DisallowAllMoves || henchman.Frozen || henchman.Paralyzed )
				return;

			Direction away = owner.GetDirectionTo( henchman );

			for ( int i = 0; i < m_FormationSteps.Length; ++i )
			{
				Direction d = (Direction)( ( (int)away + m_FormationSteps[i] ) & 0x7 );

				int x = henchman.X;
				int y = henchman.Y;

				Server.Movement.Movement.Offset( d, ref x, ref y );

				// Never park inside the owner, never leave the AI's stop radius
				// (it would just walk the henchman straight back) and never share
				// a tile with the other henchman.
				if ( owner.X == x && owner.Y == y )
					continue;

				if ( (int)owner.GetDistanceToSqrt( new Point2D( x, y ) ) > 1 )
					continue;

				if ( IsHenchmanTile( escorts, x, y, henchman.Z ) )
					continue;

				if ( !henchman.Map.CanFit( x, y, henchman.Z, 16, false, false ) )
					continue;

				if ( henchman.AIObject.DoMove( d ) )
					return;
			}
		}

		private static bool IsHenchmanTile( List<Mobile> escorts, int x, int y, int z )
		{
			for ( int i = 0; i < escorts.Count; ++i )
			{
				Mobile escort = escorts[i];

				if ( escort.X == x && escort.Y == y && Math.Abs( escort.Z - z ) < 16 )
					return true;
			}

			return false;
		}

		// ------------------------------------------------------------------
		// Paid-time clock
		// ------------------------------------------------------------------
		// Time used to drain from OnMovement, so it only moved when another
		// mobile happened to walk near the henchman. It now runs on one
		// wall-clock timer: every tick each live henchman pays for a minute
		// (5 Fame). NextMorale is the time the next minute is due, so a tick
		// that arrives late still settles the correct number of minutes.
		private static Timer m_HenchClock;
		private static readonly TimeSpan m_HenchTick = TimeSpan.FromSeconds( 60.0 );

		public static void EnsureHenchClock()
		{
			if ( m_HenchClock != null )
				return;

			m_HenchClock = Timer.DelayCall( m_HenchTick, m_HenchTick, new TimerCallback( OnHenchTick ) );
		}

		private static void OnHenchTick()
		{
			foreach ( Mobile m in World.Mobiles.Values )
				DecayHenchTime( m );
		}

		// ------------------------------------------------------------------
		// Per-henchman bandage clock
		// ------------------------------------------------------------------
		// The paid-time clock ticks once a minute, which is far too slow for
		// poison cures and wound patching. Each summoned henchman instead
		// carries its own ten-second check. The timer is stopped on death,
		// clock-out, dismissal and deletion so it cannot outlive the mobile.
		private static readonly Dictionary<Mobile, BandageTimer> m_BandageTimers = new Dictionary<Mobile, BandageTimer>();

		public static void StartBandageTimer( Mobile henchman )
		{
			if ( henchman == null || henchman.Deleted || !IsHiredHenchman( henchman ) )
				return;

			StopBandageTimer( henchman );

			BandageTimer timer = new BandageTimer( henchman );
			m_BandageTimers[henchman] = timer;
			timer.Start();
		}

		public static void StopBandageTimer( Mobile henchman )
		{
			if ( henchman == null )
				return;

			BandageTimer timer;

			if ( m_BandageTimers.TryGetValue( henchman, out timer ) )
			{
				timer.Stop();
				m_BandageTimers.Remove( henchman );
			}
		}

		private sealed class BandageTimer : Timer
		{
			private readonly Mobile m_Henchman;

			public BandageTimer( Mobile henchman )
				: base( TimeSpan.FromSeconds( 10.0 ), TimeSpan.FromSeconds( 10.0 ) )
			{
				m_Henchman = henchman;
				Priority = TimerPriority.OneSecond;
			}

			protected override void OnTick()
			{
				Mobile henchman = m_Henchman;

				if ( henchman == null )
				{
					Stop();
					return;
				}

				BaseCreature bc = henchman as BaseCreature;

				// Death, dismissal and the shard-restart clean-up all delete
				// the henchman; stop here as a safety net even if OnDelete
				// never gets a chance to run first.
				if ( bc == null || henchman.Deleted || !henchman.Alive || !bc.Controlled || !IsHiredHenchman( henchman ) )
				{
					StopBandageTimer( henchman );
					return;
				}

				BandageMySelf( henchman );
			}
		}

		private static DateTime GetNextMorale( Mobile m )
		{
			if ( m is HenchmanFighter ){ return ((HenchmanFighter)m).NextMorale; }
			if ( m is HenchmanArcher ){ return ((HenchmanArcher)m).NextMorale; }
			if ( m is HenchmanWizard ){ return ((HenchmanWizard)m).NextMorale; }
			if ( m is HenchmanMonster ){ return ((HenchmanMonster)m).NextMorale; }

			return DateTime.MinValue;
		}

		private static void SetNextMorale( Mobile m, DateTime value )
		{
			if ( m is HenchmanFighter ){ ((HenchmanFighter)m).NextMorale = value; }
			else if ( m is HenchmanArcher ){ ((HenchmanArcher)m).NextMorale = value; }
			else if ( m is HenchmanWizard ){ ((HenchmanWizard)m).NextMorale = value; }
			else if ( m is HenchmanMonster ){ ((HenchmanMonster)m).NextMorale = value; }
		}

		private static void DecayHenchTime( Mobile m )
		{
			if ( !IsHiredHenchman( m ) )
				return;

			BaseCreature bc = m as BaseCreature;

			if ( bc == null || bc.Deleted || !bc.Alive || !bc.Controlled )
				return;

			Mobile owner = bc.ControlMaster;

			if ( owner == null || owner.Deleted )
				return;

			DateTime next = GetNextMorale( m );

			// A henchman created before this clock existed (or one whose
			// constructor missed the seed) starts a fresh minute rather than
			// settling the years since DateTime.MinValue.
			if ( next == DateTime.MinValue )
			{
				SetNextMorale( m, DateTime.Now + m_HenchTick );
				return;
			}

			// Already clocked out and waiting for the two-second departure.
			if ( next == DateTime.MaxValue )
				return;

			// Bandaging now runs on its own ten-second per-henchman timer;
			// this clock only settles paid time and keeps loyalty pinned.
			bc.Loyalty = 100;

			// Rest locations follow the same rules as the summon check: the
			// owner's own house and every zero-logout region freeze the clock.
			// Push the deadline forward so leaving one never charges the time
			// spent resting.
			if ( IsInRestRegion( owner ) )
			{
				SetNextMorale( m, DateTime.Now + m_HenchTick );
				return;
			}

			if ( DateTime.Now < next )
				return;

			int steps = 1 + (int)( ( DateTime.Now - next ).TotalMinutes );

			if ( steps > 60 )
				steps = 60;

			m.Fame = m.Fame - ( 5 * steps );

			if ( m.Fame < 0 )
			{
				m.Fame = 0;
				ClockOut( bc );
				return;
			}

			SetNextMorale( m, next + TimeSpan.FromMinutes( steps ) );

			if ( m.Fame < 26 )
				SayRunningOut( m );
		}

		// Paid time is exhausted: put the gear back on the deed, clear its
		// serial and let the henchman leave. Lifted from the old OnMoving.
		private static void ClockOut( BaseCreature from )
		{
			// The henchman stays around for two seconds so the client can hear
			// the departure line; do not let another tick clock it out twice.
			SetNextMorale( from, DateTime.MaxValue );
			StopBandageTimer( from );

			bool monster = ( from is HenchmanMonster );

			// Save the gear before the deed is cleared below and the henchman
			// deletes itself.
			StashGear( from );

			ArrayList targets = new ArrayList();
			foreach ( Item item in World.Items.Values )
			if ( item is HenchmanItem )
			{
				HenchmanItem henchItem = (HenchmanItem)item;
				if ( henchItem.HenchSerial == from.Serial )
				{
					targets.Add( item );
				}
			}
			for ( int i = 0; i < targets.Count; ++i )
			{
				Item item = ( Item )targets[ i ];
				HenchmanItem henchThing = (HenchmanItem)item;
				henchThing.HenchTimer = from.Fame;
				henchThing.HenchBandages = from.Hunger;
				henchThing.LootType = LootType.Blessed;
				henchThing.HenchSerial = 0;

				if ( item is HenchmanArcherItem ){ henchThing.Name = "archer henchman"; }
				else if ( item is HenchmanFighterItem ){ henchThing.Name = "fighter henchman"; }
				else if ( item is HenchmanMonsterItem ){ henchThing.Name = "creature henchman"; monster = true; }
				else { henchThing.Name = "wizard henchman"; }

				henchThing.Visible = true;
			}

			if ( monster )
			{
				switch ( Utility.Random( 2 ) )
				{
					case 0: from.Say("There is not enough reward in this for me."); break;
					case 1: from.Say("If you hear stories of riches, come and get me."); break;
				}
			}
			else
			{
				switch ( Utility.Random( 5 ) )
				{
					case 0: from.Say("Sorry, but there is not enough reward on this journey for me."); break;
					case 1: from.Say("I think I will head back to town and get a drink."); break;
					case 2: from.Say("The risk is not worth the little reward I am getting."); break;
					case 3: from.Say("Come and find me later when you have a quest for riches."); break;
					case 4: from.Say("If you hear of any rumors of gold, come and get me."); break;
				}
			}

			// Creature henchmen can be customized too now, so close the
			// customization panels for every class when the henchman leaves.
			Server.Gumps.HenchmanCustomizeGump.CloseFor( from.ControlMaster );

			Timer.DelayCall( TimeSpan.FromSeconds( 2.0 ), new TimerCallback( from.Delete ) );
		}

		private static void SayRunningOut( Mobile from )
		{
			if ( from is HenchmanMonster )
			{
				switch ( Utility.Random( 2 ) )
				{
					case 0: from.Say("I will leave soon if we don't find treasure."); break;
					case 1: from.Say("You said there were riches, but I don't see it."); break;
				}
			}
			else
			{
				switch ( Utility.Random( 5 ) )
				{
					case 0: from.Say("I will have to leave soon if we don't find some treasure."); break;
					case 1: from.Say("I feel this quest is a dead end and may leave soon."); break;
					case 2: from.Say("This lack of treasure is not what I came along for."); break;
					case 3: from.Say("You promised riches, but I fear there is none."); break;
					case 4: from.Say("What are we looking for? It is obviously not treasure."); break;
				}
			}
		}

		public static void BandageMySelf( Mobile m )
		{
			DateTime healing = (DateTime.Now + TimeSpan.FromSeconds( 0 ) );

			if ( m is HenchmanFighter ){ healing = ((HenchmanFighter)m).Healing; }
			else if ( m is HenchmanArcher ){ healing = ((HenchmanArcher)m).Healing; }
			else if ( m is HenchmanMonster ){ healing = ((HenchmanMonster)m).Healing; }
			else if ( m is HenchmanWizard ){ healing = ((HenchmanWizard)m).Healing; }

			if ( DateTime.Now >= healing )
			{
				int nHealing = (int)(m.Skills[SkillName.Healing].Value);

				// A bandage is only worth spending when the henchman can act on
				// the problem: below 60 skill a poisoned henchman has no cure
				// branch, and a healthy one only needs patching when wounded.
				// Poison is cured even at full health, so damage is no longer
				// required for the attempt.
				bool needsBandage = m.Poisoned ? ( nHealing >= 60 ) : ( m.Hits < m.HitsMax );

				if ( (m.Hunger > 0) && needsBandage && (nHealing >= Utility.Random( 105 )) )
				{
					if ( m.Poisoned && nHealing >= 90 ){ m.CurePoison( m ); }
					else if ( m.Poisoned && nHealing >= 80 && Utility.Random( 4 ) != 1 ){ m.CurePoison( m ); }
					else if ( m.Poisoned && nHealing >= 70 && Utility.RandomBool() ){ m.CurePoison( m ); }
					else if ( m.Poisoned && nHealing >= 60 && Utility.Random( 4 ) == 1 ){ m.CurePoison( m ); }
					else if ( !m.Poisoned )
					{
						int minHeal = (int)( m.Skills[SkillName.Anatomy].Value / 4 ) + (int)( m.Skills[SkillName.Healing].Value / 4 ) + 6;
						int maxHeal = (int)( m.Skills[SkillName.Anatomy].Value / 4 ) + (int)( m.Skills[SkillName.Healing].Value / 2 ) + 20;
						m.Hits = m.Hits + Utility.RandomMinMax( minHeal, maxHeal );
					}
					m.Hunger = m.Hunger - 1;
					m.RevealingAction();
					m.PlaySound( 0x57 );

					healing = (DateTime.Now + TimeSpan.FromSeconds( Utility.RandomMinMax( 4, 8 ) ) );

					if ( m is HenchmanFighter ){ ((HenchmanFighter)m).Healing = healing; }
					else if ( m is HenchmanArcher ){ ((HenchmanArcher)m).Healing = healing; }
					else if ( m is HenchmanMonster ){ ((HenchmanMonster)m).Healing = healing; }
					else if ( m is HenchmanWizard ){ ((HenchmanWizard)m).Healing = healing; }
				}
			}
		}

		public static void OnGaveAttack( Mobile from )
		{
			if ( !(from is HenchmanMonster) )
			{
				switch ( Utility.Random( 28 ))		   
				{
					case 0: from.Say("Time to die!"); break;
					case 1: from.Say("I will send you to hell!"); break;
					case 2: from.Say("Your life ends here!"); break;
					case 3: from.Say("You are no match for me!"); break;
					case 4: from.Say("Prepare to die fool!"); break;
					case 5: from.Say("Taste my wrath and my blade!"); break;
					case 6: from.Say("Yield to me!"); break;
					case 7: from.Say("I sentence you to death!"); break;
					case 8: from.PlaySound( from.Female ? 793 : 1065 ); from.Say( "*gasp*" ); break;
					case 9: from.PlaySound( from.Female ? 0x338 : 0x44A ); from.Say( "*growls*" ); break;
					case 10: from.PlaySound( from.Female ? 797 : 1069 ); from.Say( "Hey!" ); break;
					case 11: from.PlaySound( from.Female ? 821 : 1095 ); from.Say( "*whistles*" ); break;
					case 12: from.PlaySound( from.Female ? 783 : 1054 ); from.Say( "Woohoo!" ); break;
					case 13: from.PlaySound( from.Female ? 823 : 1097 ); from.Say( "Yea!" ); break;
					case 14: from.PlaySound( from.Female ? 0x31C : 0x42C ); from.Say( "*yells*" ); break;
				}
			}
			((BaseCreature)from).Loyalty = 100;
			HenchmanFunctions.BandageMySelf( from );
		}

        public static void OnSpellAttack( Mobile from )
        {
			if ( !(from is HenchmanMonster) )
			{
				switch ( Utility.Random( 28 ))		   
				{
					case 0: from.Say("Time to die!"); break;
					case 1: from.Say("I will send you to hell!"); break;
					case 2: from.Say("Your life ends here!"); break;
					case 3: from.Say("You are no match for me!"); break;
					case 4: from.Say("Prepare to die fool!"); break;
					case 5: from.Say("Taste my wrath and my blade!"); break;
					case 6: from.Say("Yield to me!"); break;
					case 7: from.Say("I sentence you to death!"); break;
					case 8: from.PlaySound( from.Female ? 793 : 1065 ); from.Say( "*gasp*" ); break;
					case 9: from.PlaySound( from.Female ? 0x338 : 0x44A ); from.Say( "*growls*" ); break;
					case 10: from.PlaySound( from.Female ? 797 : 1069 ); from.Say( "Hey!" ); break;
					case 11: from.PlaySound( from.Female ? 821 : 1095 ); from.Say( "*whistles*" ); break;
					case 12: from.PlaySound( from.Female ? 783 : 1054 ); from.Say( "Woohoo!" ); break;
					case 13: from.PlaySound( from.Female ? 823 : 1097 ); from.Say( "Yea!" ); break;
					case 14: from.PlaySound( from.Female ? 0x31C : 0x42C ); from.Say( "*yells*" ); break;
				}
			}
			((BaseCreature)from).Loyalty = 100;
			HenchmanFunctions.BandageMySelf( from );
        }

		public static void OnGotAttack( Mobile from )
		{
			if ( !(from is HenchmanMonster) )
			{
				Server.Misc.IntelligentAction.CryOut( from );

				switch ( Utility.Random( 22 ))		   
				{
					case 0: from.Say("Is that all you got?"); break;
					case 1: from.Say("Tis but a scratch!"); break;
					case 2: from.Say("I've had worse!"); break;
					case 3: from.Say("You will have to do better than that!"); break;
					case 4: from.Say("You'll pay for that!"); break;
					case 5: from.Say("No one does that and lives!"); break;
					case 6: from.Say("It is your turn!"); break;
					case 7: from.Say("Not enough to bring me down!"); break;
					case 8: from.PlaySound( from.Female ? 793 : 1065 ); from.Say( "*gasp*" ); break;
					case 9: from.PlaySound( from.Female ? 0x338 : 0x44A ); from.Say( "*growls*" ); break;
					case 10: from.PlaySound( from.Female ? 797 : 1069 ); from.Say( "Hey!" ); break;
					case 11: from.PlaySound( from.Female ? 0x31C : 0x42C ); from.Say( "*yells*" ); break;
				}
			}
			((BaseCreature)from).Loyalty = 100;
			HenchmanFunctions.BandageMySelf( from );
		}

		public static void OnDead( Mobile from )
		{
			StopBandageTimer( from );

			// Put the henchman's equipment back on the deed before the base
			// death handling moves it to the (soon deleted) corpse.
			StashGear( from );

			ArrayList targets = new ArrayList();
			foreach ( Item item in World.Items.Values )
			if ( item is HenchmanItem )
			{
				HenchmanItem henchItem = (HenchmanItem)item;
				if ( henchItem.HenchSerial == from.Serial )
				{
					targets.Add( item );
				}
			}
			for ( int i = 0; i < targets.Count; ++i )
			{
				Item item = ( Item )targets[ i ];
				HenchmanItem henchThing = (HenchmanItem)item;
				henchThing.HenchDead = ( from.RawStr + from.RawInt + from.RawDex ) * 2;
				henchThing.HenchTimer = from.Fame;
				henchThing.HenchBandages = from.Hunger;
				henchThing.LootType = LootType.Blessed;
				henchThing.HenchSerial = 0;

				if ( item is HenchmanArcherItem ){ henchThing.Name = "dead archer henchman"; }
				else if ( item is HenchmanFighterItem ){ henchThing.Name = "dead fighter henchman"; }
				else if ( item is HenchmanMonsterItem ){ henchThing.Name = "dead creature henchman"; }
				else { henchThing.Name = "dead wizard henchman"; }

				henchThing.Visible = true;
			}

			IMount mount = from.Mount;
			if ( mount != null )
			{
				BaseCreature Horsey = (BaseCreature)mount;
				Horsey.Delete();
			}

			Mobile killer = from.FindMostRecentDamager(true);

			if ( ( killer is PlayerMobile ) && ( ((BaseCreature)from).ControlMaster != killer ) )
			{
				Server.Misc.GetPlayerInfo.MakeCriminal( killer );
				killer.Kills = killer.Kills + 1;
			}
		}

		public static void OnGive( Mobile from, Item dropped, Mobile henchman )
		{
			if ( dropped is Bandage )
			{
				henchman.Hunger = henchman.Hunger + dropped.Amount;
				if ( henchman is HenchmanMonster ){ henchman.Say("I could use these bandages. I have " + henchman.Hunger.ToString() + " of them now."); }
				else { henchman.Say("Ahhh...bandages can be of great use. I have " + henchman.Hunger.ToString() + " of them now."); }
				StampDeed( henchman );
				dropped.Delete();
			}
			else if ( dropped is LesserCurePotion || dropped is CurePotion || dropped is GreaterCurePotion )
			{
				if ( henchman is HenchmanMonster ){ henchman.Say("Good, " + from.Name + "."); }
				else { henchman.Say("Thank you, " + from.Name + "."); }

				henchman.CurePoison( henchman );
				henchman.RevealingAction();
				henchman.PlaySound( 0x2D6 );
				from.AddToBackpack( new Bottle() );
				if ( henchman.Body.IsHuman && !henchman.Mounted )
					henchman.Animate( 34, 5, 1, true, false, 0 );
				dropped.Delete();
			}
			else if ( dropped is RefreshPotion || dropped is TotalRefreshPotion )
			{
				if ( henchman is HenchmanMonster ){ henchman.Say("Good, " + from.Name + "."); }
				else { henchman.Say("Thank you, " + from.Name + "."); }

				henchman.Stam = henchman.StamMax;
				henchman.RevealingAction();
				henchman.PlaySound( 0x2D6 );
				from.AddToBackpack( new Bottle() );
				if ( henchman.Body.IsHuman && !henchman.Mounted )
					henchman.Animate( 34, 5, 1, true, false, 0 );
				dropped.Delete();
			}
			else if ( dropped is LesserHealPotion || dropped is HealPotion || dropped is GreaterHealPotion )
			{
				if ( henchman is HenchmanMonster ){ henchman.Say("Good, " + from.Name + "."); }
				else { henchman.Say("Thank you, " + from.Name + "."); }

				henchman.Hits = henchman.HitsMax;
				henchman.RevealingAction();
				henchman.PlaySound( 0x2D6 );
				from.AddToBackpack( new Bottle() );
				if ( henchman.Body.IsHuman && !henchman.Mounted )
					henchman.Animate( 34, 5, 1, true, false, 0 );
				dropped.Delete();
			}
			else if ( dropped is LesserRejuvenatePotion || dropped is RejuvenatePotion || dropped is GreaterRejuvenatePotion )
			{
				if ( henchman is HenchmanMonster ){ henchman.Say("Good, " + from.Name + "."); }
				else { henchman.Say("Thank you, " + from.Name + "."); }

				henchman.Hits = henchman.HitsMax;
				henchman.Stam = henchman.StamMax;
				henchman.Mana = henchman.ManaMax;
				henchman.RevealingAction();
				henchman.PlaySound( 0x2D6 );
				from.AddToBackpack( new Bottle() );
				if ( henchman.Body.IsHuman && !henchman.Mounted )
					henchman.Animate( 34, 5, 1, true, false, 0 );
				dropped.Delete();
			}
			else if ( dropped is LesserManaPotion || dropped is ManaPotion || dropped is GreaterManaPotion )
			{
				if ( henchman is HenchmanMonster ){ henchman.Say("Good, " + from.Name + "."); }
				else { henchman.Say("Thank you, " + from.Name + "."); }

				henchman.Mana = henchman.ManaMax;
				henchman.RevealingAction();
				henchman.PlaySound( 0x2D6 );
				from.AddToBackpack( new Bottle() );
				if ( henchman.Body.IsHuman && !henchman.Mounted )
					henchman.Animate( 34, 5, 1, true, false, 0 );
				dropped.Delete();
			}
			else 
			{
				int nAmount = dropped.Amount;
				int nGold = 0;

				if ( dropped is DDSilver ){ double dGold = (nAmount / 5); nGold = (int)(Math.Floor(dGold)); }
				else if ( dropped is DDCopper ){ double dGold = (nAmount / 10); nGold = (int)(Math.Floor(dGold)); }
				else if ( dropped is DDJewels ){ nGold = nAmount * 2; }
				else if ( dropped is DDXormite ){ nGold = nAmount * 3; }
				else if ( dropped is Crystals ){ nGold = nAmount * 5; }
				else if ( dropped is Gold ){ nGold = nAmount; }
				else if ( dropped is DDGemstones ){ nGold = nAmount * 2; }
				else if ( dropped is DDGoldNuggets ){ nGold = nAmount; }

				else if ( dropped is JewelryRing ){ nGold = Utility.Random( 50,300 ); }
				else if ( dropped is JewelryNecklace ){ nGold = Utility.Random( 50,300 ); }
				else if ( dropped is JewelryEarrings ){ nGold = Utility.Random( 50,300 ); }
				else if ( dropped is JewelryBracelet ){ nGold = Utility.Random( 50,300 ); }
				else if ( dropped is JewelryCirclet ){ nGold = Utility.Random( 50,300 ); }

				else if ( dropped is Amber ){ nGold = nAmount*12; }
				else if ( dropped is Amethyst ){ nGold = nAmount*25; }
				else if ( dropped is Citrine ){ nGold = nAmount*12; }
				else if ( dropped is Diamond ){ nGold = nAmount*50; }
				else if ( dropped is Emerald ){ nGold = nAmount*25; }
				else if ( dropped is Ruby ){ nGold = nAmount*19; }
				else if ( dropped is Sapphire ){ nGold = nAmount*25; }
				else if ( dropped is StarSapphire ){ nGold = nAmount*31; }
				else if ( dropped is Tourmaline ){ nGold = nAmount*23; }

				if ( nGold > 0 )
				{
					if ( henchman.Fame >= 1800 )
					{
						if ( henchman is HenchmanMonster ){ henchman.Say("Sorry, " + from.Name + "...but my bag is full."); }
						else { henchman.Say("Thank you, " + from.Name + "...but my treasure bag is full."); }
					}
					else
					{
						if ( henchman is HenchmanMonster ){ henchman.Say("Good, more treasure for me."); }
						else { henchman.Say("Ahhh...a cut of the treasure. This journey is worth the risk."); }

						if ( (henchman.Fame + nGold) > 1800 ){ henchman.Fame = 1800; }
						else { henchman.Fame = henchman.Fame + nGold; }
						int nTime = (int)(henchman.Fame/5);
						from.SendMessage("" + henchman.Name + " will probably adventure with you for another " + nTime.ToString() + " minutes.");
						StampDeed( henchman );
						dropped.Delete();
					}
				}
				else
				{
					if ( henchman is HenchmanMonster ){ henchman.Say("No, " + from.Name + "...but that is useless to me."); }
					else { henchman.Say("Sorry, " + from.Name + "...but I can't see much value in that."); }
				}
			}

			((BaseCreature)henchman).Loyalty = 100;
		}

		// The highest non-secondary skill of a henchman's owner, floored at 31
		// so even a low-skill character hires a usable henchman. The deed and
		// the information gump both go through here, so the value they apply
		// can never disagree.
		public static double GetOwnerSkill( Mobile owner )
		{
			double nSkills = 0.0;

			for ( int i = 0; i < owner.Skills.Length; ++i )
			{
				Skill skill = owner.Skills[i];

				if ( skill != null && !skill.IsSecondarySkill() && skill.Base > nSkills )
					nSkills = skill.Base;
			}

			if ( nSkills < 31.0 )
				nSkills = 31.0;

			return nSkills;
		}

		// A henchman's stats, skills and resistances are seeded when its deed
		// creates it. The information gump calls this first, so a henchman
		// hired before the owner trained further is re-derived from the
		// owner's current skill and str/dex/int total before it is shown.
		public static void RefreshFromOwner( Mobile henchman )
		{
			BaseCreature bc = henchman as BaseCreature;

			if ( bc == null || bc.Deleted || !bc.Alive || !bc.Controlled )
				return;

			Mobile owner = bc.ControlMaster;

			if ( owner == null || owner.Deleted )
				return;

			double nSkills = GetOwnerSkill( owner );
			int nStats = owner.RawStr + owner.RawDex + owner.RawInt;

			if ( bc is HenchmanMonster )
				((HenchmanMonster)bc).RefreshFromOwner( nSkills, nStats );
			else if ( bc is HenchmanFighter )
				((HenchmanFighter)bc).RefreshFromOwner( nSkills, nStats );
			else if ( bc is HenchmanArcher )
				((HenchmanArcher)bc).RefreshFromOwner( nSkills, nStats );
			else if ( bc is HenchmanWizard )
				((HenchmanWizard)bc).RefreshFromOwner( nSkills, nStats );
		}

		// The three human henchman classes derive HitsMax/StamMax/ManaMax from
		// their effective Str/Dex/Int through MyServerSettings.HenchmanLevelMod
		// (the S_PlayerLevelMod multiplier players use) and pass that base in
		// here, so gear Str/Dex/Int mods convert at that ratio instead of
		// BaseCreature's 1:1 seed offset. This adds the AosAttributes pool bonus
		// (BonusHits/BonusStam/BonusMana) the way PlayerMobile does and keeps
		// the result inside the same 1..65000 range BaseCreature uses.
		public static int GetEquipmentPoolMax( Mobile henchman, AosAttribute attribute, int baseValue )
		{
			int value = baseValue + AosAttributes.GetValue( henchman, attribute );

			if ( value < 1 )
				value = 1;
			else if ( value > 65000 )
				value = 65000;

			return value;
		}

		// A removed item may leave a pool above the new maximum, while a freshly
		// summoned henchman must start at the equipment-boosted maximum. Passing
		// fill=false clamps the current values, fill=true restores them to full.
		// CheckStatTimers() also re-arms the regeneration timers at the new rates.
		public static void RefreshEquipmentPools( Mobile henchman, bool fill )
		{
			if ( henchman == null || henchman.Deleted )
				return;

			henchman.Hits = ( fill ? henchman.HitsMax : Math.Min( henchman.Hits, henchman.HitsMax ) );
			henchman.Stam = ( fill ? henchman.StamMax : Math.Min( henchman.Stam, henchman.StamMax ) );
			henchman.Mana = ( fill ? henchman.ManaMax : Math.Min( henchman.Mana, henchman.ManaMax ) );

			henchman.CheckStatTimers();
		}

		public static void NormalizeArmor( BaseCreature friend )
		{
			if ( friend.ColdResistance > 70 ){ friend.ColdResistSeed = friend.ColdResistSeed - (friend.ColdResistance - friend.ColdResistSeed); }
			if ( friend.FireResistance > 70 ){ friend.FireResistSeed = friend.FireResistSeed - (friend.FireResistance - friend.FireResistSeed); }
			if ( friend.PoisonResistance > 70 ){ friend.PoisonResistSeed = friend.PoisonResistSeed - (friend.PoisonResistance - friend.PoisonResistSeed); }
			if ( friend.EnergyResistance > 70 ){ friend.EnergyResistSeed = friend.EnergyResistSeed - (friend.EnergyResistance - friend.EnergyResistSeed); }
			if ( friend.PhysicalResistance > 70 ){ friend.PhysicalResistanceSeed = friend.PhysicalResistanceSeed - (friend.PhysicalResistance - friend.PhysicalResistanceSeed); }
		}

		public static void DressUp( HenchmanItem henchman, BaseCreature friend, Mobile from )
		{
			bool isOriental = Server.Misc.GetPlayerInfo.OrientalPlay( from );
			bool isEvil = Server.Misc.GetPlayerInfo.EvilPlay( from );

			if ( henchman is HenchmanWizardItem )
			{
				if ( isEvil == true && henchman.HenchGearColor != 0x485 && henchman.HenchGearColor != 0x497 && henchman.HenchGearColor != 0x4E9 )
				{
					henchman.HenchTitle = TavernPatrons.GetEvilTitle();
					friend.Title = henchman.HenchTitle;
					henchman.HenchGearColor = Utility.RandomList( 0x485, 0x497, 0x4E9 );
					henchman.Hue = henchman.HenchGearColor;
					henchman.HenchCloakColor = Utility.RandomList( 0x485, 0x497, 0x4E9 );
					if ( Utility.Random( 2 ) == 1 ){ henchman.HenchHatColor = henchman.HenchGearColor; } else { henchman.HenchHatColor = henchman.HenchCloakColor; }
				}

				if ( ( henchman.HenchBody == 401 ) && ( henchman.HenchRobe == 1 ) )
				{
					Item Armor4 = new GildedDress();
						Armor4.Hue = henchman.HenchGearColor;
						Armor4.Movable = false;
						BaseClothing Barmor4 = (BaseClothing)Armor4; Barmor4.StrRequirement = 1;
						Armor4.Name = "Robe";
						Armor4.LootType = LootType.Blessed;
							friend.AddItem( Armor4 );
				}
				else 
				{
					Item Armor4 = new Robe();
						Armor4.Hue = henchman.HenchGearColor;
						Armor4.Movable = false;
						BaseClothing Barmor4 = (BaseClothing)Armor4; Barmor4.StrRequirement = 1;
						Armor4.Name = "Robe";
						Armor4.LootType = LootType.Blessed;
							friend.AddItem( Armor4 );
				}

				Item Gear1 = new WizardsHat();
					Gear1.ItemID = henchman.HenchHelmID; if ( isOriental == true ){ Gear1.ItemID = 0x2798; }
					Gear1.Hue = henchman.HenchHatColor;
					Gear1.Movable = false;
					BaseClothing BarmorH = (BaseClothing)Gear1; BarmorH.StrRequirement = 1;
					Gear1.LootType = LootType.Blessed;
					Gear1.Name = "Hat";
						friend.AddItem( Gear1 );

				Item Gear3 = new WizardStaff();
					Gear3.ItemID = henchman.HenchWeaponID;
					Gear3.Movable = false;
					BaseWeapon Bwep = (BaseWeapon)Gear3; Bwep.StrRequirement = 1;
					Gear3.LootType = LootType.Blessed;
					Gear3.Name = "Weapon";
						friend.AddItem( Gear3 );

				if ( henchman.HenchCloak == 1 )
				{
					Item Capes = new Cloak();
						Capes.Hue = henchman.HenchCloakColor;
						Capes.Movable = false;
						BaseClothing Caper = (BaseClothing)Capes; Caper.StrRequirement = 1;
						Capes.LootType = LootType.Blessed;
							friend.AddItem( Capes );
				}

				Item Bootsy = new Boots();
					Bootsy.Hue = 0x967;
					Bootsy.Movable = false;
					BaseClothing Booty = (BaseClothing)Bootsy; Booty.StrRequirement = 1;
					Bootsy.LootType = LootType.Blessed;
						friend.AddItem( Bootsy );

				if ( henchman.HenchGloves > 1 )
				{
					Item Gloves = new LeatherGloves();
						Gloves.Hue = henchman.HenchCloakColor;
						Gloves.Movable = false;
						BaseArmor Glove = (BaseArmor)Gloves; Glove.StrRequirement = 1;
						Gloves.LootType = LootType.Blessed;
						Gloves.Name = "Gloves";
							friend.AddItem( Gloves );
				}
			}
			else if ( henchman is HenchmanFighterItem )
			{
				if ( isEvil == true && henchman.HenchGearColor != 0x485 && henchman.HenchGearColor != 0x497 && henchman.HenchGearColor != 0x4E9 )
				{
					henchman.HenchTitle = TavernPatrons.GetEvilTitle();
					friend.Title = henchman.HenchTitle;
					henchman.HenchGearColor = Utility.RandomList( 0x485, 0x497, 0x4E9 );
					henchman.Hue = henchman.HenchGearColor;
					henchman.HenchCloakColor = Utility.RandomList( 0x485, 0x497, 0x4E9 );
					if ( henchman.HenchHelmID > 0 ){ henchman.HenchHelmID = 0x2FBB; }
					switch ( Utility.Random( 2 ))		   
					{
						case 0: henchman.HenchShieldID = 0x2FC8; break;
						case 1: henchman.HenchShieldID = 0x1BC3; break;
					}
				}

				if ( henchman.HenchArmorType != 1 )
				{
					Item Armor0 = new PlateArms(); if ( isOriental == true ){ Armor0.ItemID = 0x2780; }
						Armor0.Hue = henchman.HenchGearColor;
						Armor0.Movable = false;
						BaseArmor Barmor0 = (BaseArmor)Armor0; Barmor0.StrRequirement = 1;
						Armor0.Name = "Armor";
						Armor0.LootType = LootType.Blessed;
							friend.AddItem( Armor0 );

					Item Armor1 = new PlateLegs(); if ( isOriental == true ){ Armor1.ItemID = 0x2788; }
						Armor1.Hue = henchman.HenchGearColor;
						Armor1.Movable = false;
						BaseArmor Barmor1 = (BaseArmor)Armor1; Barmor1.StrRequirement = 1;
						Armor1.Name = "Armor";
						Armor1.LootType = LootType.Blessed;
							friend.AddItem( Armor1 );

						if ( isOriental == true )
						{ 
							Item Bootsy = new Boots();
								Bootsy.Hue = 0x967;
								Bootsy.ItemID = 0x2796;
								Bootsy.Movable = false;
								BaseClothing Booty = (BaseClothing)Bootsy; Booty.StrRequirement = 1;
								Bootsy.LootType = LootType.Blessed;
									friend.AddItem( Bootsy );
						}

					Item Armor2 = new PlateGloves();
						Armor2.Hue = henchman.HenchGearColor;
						Armor2.Movable = false;
						BaseArmor Barmor2 = (BaseArmor)Armor2; Barmor2.StrRequirement = 1;
						Armor2.Name = "Armor";
						Armor2.LootType = LootType.Blessed;
							friend.AddItem( Armor2 );

					Item Armor3 = new PlateGorget(); if ( isOriental == true ){ Armor3.ItemID = 0x2779; }
						Armor3.Hue = henchman.HenchGearColor;
						Armor3.Movable = false;
						BaseArmor Barmor3 = (BaseArmor)Armor3; Barmor3.StrRequirement = 1;
						Armor3.Name = "Armor";
						Armor3.LootType = LootType.Blessed;
							friend.AddItem( Armor3 );

					if ( henchman.HenchBody == 401 )
					{
						Item Armor4 = new FemalePlateChest(); if ( isOriental == true ){ Armor4.ItemID = 0x277D; }
							Armor4.Hue = henchman.HenchGearColor;
							Armor4.Movable = false;
							BaseArmor Barmor4 = (BaseArmor)Armor4; Barmor4.StrRequirement = 1;
							Armor4.Name = "Armor";
							Armor4.LootType = LootType.Blessed;
								friend.AddItem( Armor4 );
					}
					else 
					{
						Item Armor4 = new PlateChest(); if ( isOriental == true ){ Armor4.ItemID = 0x277D; }
							Armor4.Hue = henchman.HenchGearColor;
							Armor4.Movable = false;
							BaseArmor Barmor4 = (BaseArmor)Armor4; Barmor4.StrRequirement = 1;
							Armor4.Name = "Armor";
							Armor4.LootType = LootType.Blessed;
								friend.AddItem( Armor4 );
					}
				}
				else
				{
					Item Armor0 = new RingmailArms(); if ( isOriental == true ){ Armor0.ItemID = 0x277F; }
						Armor0.Hue = henchman.HenchGearColor;
						Armor0.Movable = false;
						BaseArmor Barmor0 = (BaseArmor)Armor0; Barmor0.StrRequirement = 1;
						Armor0.Name = "Armor";
						Armor0.LootType = LootType.Blessed;
							friend.AddItem( Armor0 );

					Item Armor1 = new RingmailLegs(); if ( isOriental == true ){ Armor1.ItemID = 0x278D; }
						Armor1.Hue = henchman.HenchGearColor;
						Armor1.Movable = false;
						BaseArmor Barmor1 = (BaseArmor)Armor1; Barmor1.StrRequirement = 1;
						Armor1.Name = "Armor";
						Armor1.LootType = LootType.Blessed;
							friend.AddItem( Armor1 );

					Item Armor2 = new RingmailGloves();
						Armor2.Hue = henchman.HenchGearColor;
						Armor2.Movable = false;
						BaseArmor Barmor2 = (BaseArmor)Armor2; Barmor2.StrRequirement = 1;
						Armor2.Name = "Armor";
						Armor2.LootType = LootType.Blessed;
							friend.AddItem( Armor2 );

					Item Armor3 = new PlateGorget(); if ( isOriental == true ){ Armor3.ItemID = 0x2779; }
						Armor3.Hue = henchman.HenchGearColor;
						Armor3.Movable = false;
						BaseArmor Barmor3 = (BaseArmor)Armor3; Barmor3.StrRequirement = 1;
						Armor3.Name = "Armor";
						Armor3.LootType = LootType.Blessed;
							friend.AddItem( Armor3 );

					Item Armor4 = new ChainChest(); if ( isOriental == true ){ Armor4.ItemID = 0x277D; }
						Armor4.Hue = henchman.HenchGearColor;
						Armor4.Movable = false;
						BaseArmor Barmor4 = (BaseArmor)Armor4; Barmor1.StrRequirement = 1;
						Armor4.Name = "Armor";
						Armor4.LootType = LootType.Blessed;
							friend.AddItem( Armor4 );

					Item Bootsy = new Boots();
						Bootsy.Hue = 0x967;
						if ( isOriental == true ){ Bootsy.ItemID = 0x2796; }
						Bootsy.Movable = false;
						BaseClothing Booty = (BaseClothing)Bootsy; Booty.StrRequirement = 1;
						Bootsy.LootType = LootType.Blessed;
							friend.AddItem( Bootsy );
				}

				if ( henchman.HenchHelmID > 0 )
				{
					Item Gear1 = new PlateHelm();
						Gear1.ItemID = henchman.HenchHelmID; if ( isOriental == true ){ Gear1.ItemID = 0x2785; }
						Gear1.Hue = henchman.HenchGearColor;
						Gear1.Movable = false;
						BaseArmor BarmorH = (BaseArmor)Gear1; BarmorH.StrRequirement = 1;
						Gear1.LootType = LootType.Blessed;
						Gear1.Name = "Helm";
							friend.AddItem( Gear1 );
				}

				Item Gear2 = new BronzeShield();
					Gear2.ItemID = henchman.HenchShieldID;
					Gear2.Movable = false;
					BaseArmor BarmorS = (BaseArmor)Gear2; BarmorS.StrRequirement = 1;
					Gear2.LootType = LootType.Blessed;
					Gear2.Name = "Shield";
						friend.AddItem( Gear2 );

				if ( henchman.HenchWeaponType != 1 )
				{
					Item Gear3 = new Longsword();
						Gear3.ItemID = henchman.HenchWeaponID;
						Gear3.Movable = false;
						BaseWeapon Bwep = (BaseWeapon)Gear3; Bwep.StrRequirement = 1;
						Gear3.LootType = LootType.Blessed;
						Gear3.Name = "Weapon";
							friend.AddItem( Gear3 );
				}
				else
				{
					Item Gear3 = new Mace();
						Gear3.ItemID = henchman.HenchWeaponID;
						Gear3.Movable = false;
						BaseWeapon Bwep = (BaseWeapon)Gear3; Bwep.StrRequirement = 1;
						Gear3.LootType = LootType.Blessed;
						Gear3.Name = "Weapon";
							friend.AddItem( Gear3 );
				}

				if ( henchman.HenchCloak == 1 )
				{
					Item Capes = new Cloak();
						Capes.Hue = henchman.HenchCloakColor;
						Capes.Movable = false;
						BaseClothing Caper = (BaseClothing)Capes; Caper.StrRequirement = 1;
						Capes.LootType = LootType.Blessed;
							friend.AddItem( Capes );
				}
			}
			else
			{
				if ( isEvil == true && henchman.HenchGearColor != 0x485 && henchman.HenchGearColor != 0x497 && henchman.HenchGearColor != 0x4E9 )
				{
					henchman.HenchTitle = TavernPatrons.GetEvilTitle();
					friend.Title = henchman.HenchTitle;
					henchman.HenchGearColor = Utility.RandomList( 0x485, 0x497, 0x4E9 );
					henchman.Hue = henchman.HenchGearColor;
					henchman.HenchCloakColor = Utility.RandomList( 0x485, 0x497, 0x4E9 );
					if ( henchman.HenchHelmID > 0 && Utility.RandomBool() ){ henchman.HenchHelmID = 0x278E; }
				}

				if ( henchman.HenchArmorType != 1 )
				{
					Item Armor0 = new LeatherArms(); if ( isOriental == true ){ Armor0.ItemID = 0x277E; }
						Armor0.Hue = henchman.HenchGearColor;
						Armor0.Movable = false;
						BaseArmor Barmor0 = (BaseArmor)Armor0; Barmor0.StrRequirement = 1;
						Armor0.Name = "Armor";
						Armor0.LootType = LootType.Blessed;
							friend.AddItem( Armor0 );

					Item Armor1 = new LeatherLegs(); if ( isOriental == true ){ Armor1.ItemID = 0x2791; }
						Armor1.Hue = henchman.HenchGearColor;
						Armor1.Movable = false;
						BaseArmor Barmor1 = (BaseArmor)Armor1; Barmor1.StrRequirement = 1;
						Armor1.Name = "Armor";
						Armor1.LootType = LootType.Blessed;
							friend.AddItem( Armor1 );

					Item Armor2 = new LeatherGloves();
						Armor2.Hue = henchman.HenchGearColor;
						Armor2.Movable = false;
						BaseArmor Barmor2 = (BaseArmor)Armor2; Barmor2.StrRequirement = 1;
						Armor2.Name = "Armor";
						Armor2.LootType = LootType.Blessed;
							friend.AddItem( Armor2 );

					Item Armor3 = new LeatherGorget(); if ( isOriental == true ){ Armor3.ItemID = 0x277A; }
						Armor3.Hue = henchman.HenchGearColor;
						Armor3.Movable = false;
						BaseArmor Barmor3 = (BaseArmor)Armor3; Barmor3.StrRequirement = 1;
						Armor3.Name = "Armor";
						Armor3.LootType = LootType.Blessed;
							friend.AddItem( Armor3 );

					if ( henchman.HenchBody == 401 )
					{
						Item Armor4 = new FemaleLeatherChest(); if ( isOriental == true ){ Armor4.ItemID = 0x2793; }
							Armor4.Hue = henchman.HenchGearColor;
							Armor4.Movable = false;
							BaseArmor Barmor4 = (BaseArmor)Armor4; Barmor4.StrRequirement = 1;
							Armor4.Name = "Armor";
							Armor4.LootType = LootType.Blessed;
								friend.AddItem( Armor4 );
					}
					else 
					{
						Item Armor4 = new LeatherChest(); if ( isOriental == true ){ Armor4.ItemID = 0x2793; }
							Armor4.Hue = henchman.HenchGearColor;
							Armor4.Movable = false;
							BaseArmor Barmor4 = (BaseArmor)Armor4; Barmor4.StrRequirement = 1;
							Armor4.Name = "Armor";
							Armor4.LootType = LootType.Blessed;
								friend.AddItem( Armor4 );
					}
				}
				else
				{
					Item Armor0 = new StuddedArms(); if ( isOriental == true ){ Armor0.ItemID = 0x277F; }
						Armor0.Hue = henchman.HenchGearColor;
						Armor0.Movable = false;
						BaseArmor Barmor0 = (BaseArmor)Armor0; Barmor0.StrRequirement = 1;
						Armor0.Name = "Armor";
						Armor0.LootType = LootType.Blessed;
							friend.AddItem( Armor0 );

					Item Armor1 = new StuddedLegs(); if ( isOriental == true ){ Armor1.ItemID = 0x2791; }
						Armor1.Hue = henchman.HenchGearColor;
						Armor1.Movable = false;
						BaseArmor Barmor1 = (BaseArmor)Armor1; Barmor1.StrRequirement = 1;
						Armor1.Name = "Armor";
						Armor1.LootType = LootType.Blessed;
							friend.AddItem( Armor1 );

					Item Armor2 = new StuddedGloves();
						Armor2.Hue = henchman.HenchGearColor;
						Armor2.Movable = false;
						BaseArmor Barmor2 = (BaseArmor)Armor2; Barmor2.StrRequirement = 1;
						Armor2.Name = "Armor";
						Armor2.LootType = LootType.Blessed;
							friend.AddItem( Armor2 );

					Item Armor3 = new StuddedGorget(); if ( isOriental == true ){ Armor3.ItemID = 0x277A; }
						Armor3.Hue = henchman.HenchGearColor;
						Armor3.Movable = false;
						BaseArmor Barmor3 = (BaseArmor)Armor3; Barmor3.StrRequirement = 1;
						Armor3.Name = "Armor";
						Armor3.LootType = LootType.Blessed;
							friend.AddItem( Armor3 );

					if ( henchman.HenchBody == 401 )
					{
						Item Armor4 = new FemaleStuddedChest(); if ( isOriental == true ){ Armor4.ItemID = 0x2793; }
							Armor4.Hue = henchman.HenchGearColor;
							Armor4.Movable = false;
							BaseArmor Barmor4 = (BaseArmor)Armor4; Barmor4.StrRequirement = 1;
							Armor4.Name = "Armor";
							Armor4.LootType = LootType.Blessed;
								friend.AddItem( Armor4 );
					}
					else 
					{
						Item Armor4 = new StuddedChest(); if ( isOriental == true ){ Armor4.ItemID = 0x2793; }
							Armor4.Hue = henchman.HenchGearColor;
							Armor4.Movable = false;
							BaseArmor Barmor4 = (BaseArmor)Armor4; Barmor4.StrRequirement = 1;
							Armor4.Name = "Armor";
							Armor4.LootType = LootType.Blessed;
								friend.AddItem( Armor4 );
					}
				}

				Item Gear1 = new LeatherCap();
					Gear1.ItemID = henchman.HenchHelmID; if ( isOriental == true ){ Gear1.ItemID = 0x2798; }
					Gear1.Hue = henchman.HenchGearColor;
					Gear1.Movable = false;
					BaseArmor BarmorH = (BaseArmor)Gear1; BarmorH.StrRequirement = 1;
					Gear1.LootType = LootType.Blessed;
					Gear1.Name = "Helm";
						friend.AddItem( Gear1 );

				if ( henchman.HenchWeaponType != 1 )
				{
					Item Gear3 = new Bow();
						Gear3.ItemID = henchman.HenchWeaponID; if ( isOriental == true ){ Gear3.ItemID = 0x27A5; }
						Gear3.Movable = false;
						BaseWeapon Bwep = (BaseWeapon)Gear3; Bwep.StrRequirement = 1;
						Gear3.LootType = LootType.Blessed;
						Gear3.Name = "Weapon";
							friend.AddItem( Gear3 );
				}
				else
				{
					Item Gear3 = new Crossbow();
						Gear3.ItemID = henchman.HenchWeaponID;
						Gear3.Movable = false;
						BaseWeapon Bwep = (BaseWeapon)Gear3; Bwep.StrRequirement = 1;
						Gear3.LootType = LootType.Blessed;
						Gear3.Name = "Weapon";
							friend.AddItem( Gear3 );
				}

				if ( henchman.HenchCloak == 1 )
				{
					Item Capes = new Cloak();
						Capes.Hue = henchman.HenchCloakColor;
						Capes.Movable = false;
						BaseClothing Caper = (BaseClothing)Capes; Caper.StrRequirement = 1;
						Capes.LootType = LootType.Blessed;
							friend.AddItem( Capes );
				}

				Item Bootsy = new Boots();
					Bootsy.Hue = 0x967;
					if ( isOriental == true ){ Bootsy.ItemID = 0x2796; }
					Bootsy.Movable = false;
					BaseClothing Booty = (BaseClothing)Bootsy; Booty.StrRequirement = 1;
					Bootsy.LootType = LootType.Blessed;
						friend.AddItem( Bootsy );
			}

			// The crafted defaults above are intentionally created generously
			// first (for hue/art selection); apply the henchman equipment rules
			// in one place so every default piece is movable, regular loot,
			// strength requirement 10, and properly named.
			List<Item> defaultGear = new List<Item>( friend.Items );
			for ( int i = 0; i < defaultGear.Count; ++i )
			{
				if ( IsEquipment( defaultGear[i] ) )
					SetDefaultGearProperties( defaultGear[i] );
			}
		}

		public static bool IsEquipment( Item item )
		{
			if ( item == null || item.Deleted )
				return false;

			Layer layer = item.Layer;

			return layer != Layer.Invalid && layer != Layer.Backpack && layer != Layer.Mount
				&& layer != Layer.Hair && layer != Layer.FacialHair && layer != Layer.Bank
				&& layer != Layer.ShopBuy && layer != Layer.ShopResale && layer != Layer.ShopSell;
		}

		private static bool IsHandItem( Item item )
		{
			return item != null && ( item.Layer == Layer.OneHanded || item.Layer == Layer.TwoHanded );
		}

		private static bool IsFighterWeapon( Item item )
		{
			BaseWeapon weapon = item as BaseWeapon;
			if ( weapon == null )
				return false;

			SkillName skill = weapon.Skill;

			return skill == SkillName.Swords || skill == SkillName.Bludgeoning || skill == SkillName.Fencing;
		}

		private static bool IsBowOrCrossbow( Item item )
		{
			BaseRanged ranged = item as BaseRanged;
			if ( ranged == null )
				return false;

			Type ammo = ranged.AmmoType;

			return ammo == typeof( Arrow ) || ammo == typeof( Bolt );
		}

		// Harpoons are throwing weapons (they fire HarpoonRope), so no henchman
		// class can use one: a fighter cannot melee with it, an archer cannot
		// fire it like a bow, and a mage cannot aim it at all.
		private static bool IsHarpoon( Item item )
		{
			return item is IHarpoon;
		}

		// Blowguns (and their darts) are loaded and fired through the Ninjitsu
		// weapon UI instead of a normal weapon swing, so no henchman class can
		// use one either. FukiyaDarts are ammunition (Layer.Invalid), so they
		// are only listed here to keep the rule explicit.
		private static bool IsBlowgun( Item item )
		{
			return item is Fukiya || item is FukiyaDarts;
		}

		private static bool InhibitsPassiveMeditation( Item item )
		{
			BaseArmor armor = item as BaseArmor;
			if ( armor == null )
				return false;

			Layer layer = armor.Layer;

			if ( layer != Layer.Neck && layer != Layer.Gloves && layer != Layer.Helm && layer != Layer.Arms
				&& layer != Layer.InnerLegs && layer != Layer.Pants
				&& layer != Layer.InnerTorso && layer != Layer.Shirt
				&& layer != Layer.Shoes && layer != Layer.Cloak && layer != Layer.OuterTorso )
				return false;

			if ( armor.ArmorAttributes.MageArmor != 0 || armor.Attributes.SpellChanneling != 0 )
				return false;

			return armor.MeditationAllowance != ArmorMeditationAllowance.All;
		}

		public static void SetDefaultGearProperties( Item item )
		{
			if ( item == null || item.Deleted )
				return;

			item.Movable = true;
			item.LootType = LootType.Regular;

			BaseWeapon weapon = item as BaseWeapon;
			if ( weapon != null )
			{
				weapon.StrRequirement = 10;
				item.Name = "henchman's weapon";
				return;
			}

			BaseArmor armor = item as BaseArmor;
			if ( armor != null )
			{
				armor.StrRequirement = 10;
			}
			else
			{
				BaseClothing clothing = item as BaseClothing;
				if ( clothing != null )
					clothing.StrRequirement = 10;
			}

			item.Name = "henchman's armor";
		}

		private static void NormalizeLegacyGear( Item item )
		{
			if ( item == null || item.Deleted || item.Movable || item.LootType != LootType.Blessed )
				return;

			SetDefaultGearProperties( item );
		}

		public static bool CanUseHenchman( Mobile henchman, Mobile from )
		{
			if ( henchman == null || from == null || henchman.Deleted || from.Deleted )
				return false;

			if ( from.AccessLevel >= AccessLevel.GameMaster && from.AccessLevel > henchman.AccessLevel )
				return true;

			BaseCreature bc = henchman as BaseCreature;
			if ( bc == null || bc.ControlMaster != from )
				return false;

			if ( !from.Alive || !henchman.Alive || henchman.Map == Map.Internal )
				return false;

			if ( from.Map != henchman.Map )
				return false;

			return from.InRange( henchman.Location, 2 );
		}

		// Human henchmen (fighter, archer, wizard) take the elemental split of
		// their attacks from the weapon they wield, exactly like a player.
		// Creature henchmen keep their own creature damage types.
		public static bool UsesWeaponDamageTypes( Mobile m )
		{
			return m is HenchmanFighter || m is HenchmanArcher || m is HenchmanWizard;
		}

		// Equipment lent to a henchman keeps its condition. The henchman is a
		// clientless NPC, so its owner cannot keep the gear repaired, and a
		// worn-out item is destroyed (and dropped from the deed's stash) with
		// no way to get it back -- so no wear is applied while a henchman is
		// the one wielding or wearing it, including the acid-blood hits that
		// otherwise scar a melee weapon. The check is made against the wielder
		// at hit time, so taking an item back to a player restores normal wear;
		// no per-item flag or serialization change is involved.
		public static bool IgnoresDurability( Mobile m )
		{
			if ( m == null )
				return false;

			return m is HenchmanFighter || m is HenchmanArcher || m is HenchmanWizard || m is HenchmanMonster;
		}

		// Enchantment-point spending (the IGiftable and ILevelable gumps) is
		// restricted while the artefact is on a henchman: only that henchman's
		// owner may spend its points. Items that are not carried by a henchman
		// are not restricted here. GMs keep their usual override, matching the
		// paperdoll access rules in CanUseHenchman.
		public const string HenchmanPointsRefused = "You cannot spend the enchantment points on another person's henchman.";

		// Trinket-slot items carry their own skill and attunement checks, but
		// those checks speak to the henchman, which has no client. The
		// validation below repeats the result as speech the owner can hear.
		public const string HenchmanNoSkill = "I don't have the skills to use that.";
		public const string HenchmanAttunedElsewhere = "That's attuned to someone else.";
		public const string HenchmanNoUse = "I have no use for that.";

		public static bool CanSpendHenchmanPoints( Item item, Mobile from )
		{
			if ( item == null || item.Deleted || from == null || from.Deleted )
				return false;

			Mobile holder = item.RootParent as Mobile;

			if ( holder == null || !( holder is HenchmanFighter || holder is HenchmanArcher || holder is HenchmanWizard || holder is HenchmanMonster ) )
				return true;

			BaseCreature bc = (BaseCreature)holder;

			return from == bc.ControlMaster || ( from.AccessLevel >= AccessLevel.GameMaster && from.AccessLevel > holder.AccessLevel );
		}

		private static bool IsPlayerBoundTrinket( Item item )
		{
			return item is DeathKnightSpellbook
				|| item is AncientSpellbook
				|| item is HolySymbol
				|| item is SavageTalisman
				|| item is OldSwordTalisman
				|| item is RuneOfVirtue
				|| item is OrbOfTheAbyss
				|| item is CodexWisdom;
		}

		private static bool MeetsTrinketSkillRequirements( Mobile henchman, Item item )
		{
			Spellbook spellbook = item as Spellbook;
			if ( spellbook != null )
				return spellbook.HasRequiredSkill( henchman );

			BaseInstrument instrument = item as BaseInstrument;
			if ( instrument != null )
				return henchman.Skills[SkillName.Musicianship].Base >= 30;

			return true;
		}

		public static bool ValidateHenchmanEquip( Mobile henchman, Item item )
		{
			m_HandToHandWarning = false;

			if ( m_RestoringGear )
				return true;

			if ( item == null || item.Deleted )
				return false;

			if ( item.Nontransferable || item is Server.Engines.Avatar.IAvatarOnlyItem )
			{
				henchman.Say( "I cannot use that." );
				return false;
			}

			// Spellbooks, instruments and the player-bound trinkets have
			// their own CanEquip checks. Those messages are sent to the
			// clientless henchman, so evaluate the same rules here and let
			// the henchman say the refusal out loud. Player-bound items are
			// always refused, even when the bound player owns the henchman.
			if ( IsPlayerBoundTrinket( item ) )
			{
				henchman.Say( HenchmanAttunedElsewhere );
				return false;
			}

			if ( item is MagicRuneBag )
			{
				henchman.Say( HenchmanNoUse );
				return false;
			}

			if ( item.Layer == Layer.Trinket && !MeetsTrinketSkillRequirements( henchman, item ) )
			{
				henchman.Say( HenchmanNoSkill );
				return false;
			}

			if ( henchman is HenchmanWizard )
			{
				if ( IsHandItem( item ) )
				{
					// A mage has no idea how to aim a bow, crossbow, harpoon,
					// blowgun or a set of throwing gloves, so those are refused
					// even when the weapon is spell channelling (this check wins
					// over the cast test below, which only asks whether casting
					// is allowed).
					if ( IsBowOrCrossbow( item ) || IsHarpoon( item ) || IsBlowgun( item ) || item is IThrowingGloves )
					{
						henchman.Say( "I have no idea how to handle such a weapon." );
						return false;
					}

					if ( !item.AllowEquipedCast( henchman ) )
					{
						henchman.Say( "I can't cast spells while holding that." );
						return false;
					}

					// The weapon is accepted. Anything that is not a Marksmanship
					// weapon (the staves) is only carried: the mage cannot fight
					// hand-to-hand with it, so warn once the equip succeeds.
					BaseWeapon carried = item as BaseWeapon;
					if ( carried != null && carried.Skill != SkillName.Marksmanship )
						m_HandToHandWarning = true;
				}
				else if ( InhibitsPassiveMeditation( item ) )
				{
					// Passive meditation is how a mage henchman recovers
					// mana, so armour that would block it is refused instead
					// of being worn with a complaint.
					henchman.Say( "I won't wear that, it would inhibit my meditation." );
					return false;
				}
			}
			else if ( henchman is HenchmanFighter )
			{
				if ( IsHandItem( item ) && !( item is BaseShield ) && ( IsHarpoon( item ) || IsBlowgun( item ) || !IsFighterWeapon( item ) ) )
				{
					henchman.Say( "Give me a proper melee weapon." );
					return false;
				}
			}
			else if ( henchman is HenchmanArcher )
			{
				if ( IsHandItem( item ) && !( item is BaseShield ) && ( IsHarpoon( item ) || IsBlowgun( item ) || !IsBowOrCrossbow( item ) ) )
				{
					henchman.Say( "Give me a bow or crossbow." );
					return false;
				}
			}

			if ( !HasEnoughStrength( henchman, item ) )
			{
				m_HandToHandWarning = false;
				henchman.Say( "I'm not strong enough to use that." );
				return false;
			}

			return true;
		}

		// Mirrors the Strength checks in BaseWeapon/BaseArmor/BaseClothing.CanEquip
		// so the owner gets a visible refusal instead of the message being sent
		// to the henchman (who has no client).
		private static bool HasEnoughStrength( Mobile henchman, Item item )
		{
			BaseWeapon weapon = item as BaseWeapon;
			if ( weapon != null )
				return henchman.Str >= AOS.Scale( weapon.StrRequirement, 100 - weapon.GetLowerStatReq() );

			BaseArmor armor = item as BaseArmor;
			if ( armor != null )
			{
				int strBonus = armor.ComputeStatBonus( StatType.Str );
				return henchman.Str >= armor.ComputeStatReq( StatType.Str ) && ( henchman.Str + strBonus ) >= 1;
			}

			BaseClothing clothing = item as BaseClothing;
			if ( clothing != null )
			{
				int strBonus = clothing.ComputeStatBonus( StatType.Str );
				return henchman.Str >= clothing.ComputeStatReq( StatType.Str ) && ( henchman.Str + strBonus ) >= 1;
			}

			return true;
		}

		public static void AnnounceHandToHandWarning( Mobile henchman )
		{
			if ( !m_HandToHandWarning )
				return;

			m_HandToHandWarning = false;
			henchman.Say( "I'll carry this, but don't expect me to fight hand-to-hand." );
		}

		public static HenchmanItem FindDeed( Mobile henchman )
		{
			if ( henchman == null )
				return null;

			foreach ( Item item in World.Items.Values )
			{
				HenchmanItem deed = item as HenchmanItem;

				if ( deed != null && !deed.Deleted && deed.HenchSerial == henchman.Serial )
					return deed;
			}

			return null;
		}

		// Payment and bandage gifts only change the live Fame/Hunger, and the
		// deed is what the next summon reads, so a top-up used to be lost the
		// moment the shard restarted: the clean-up deletes the henchman without
		// writing the deed. Stamp both values whenever the henchman is paid or
		// handed bandages, so what was given is durable without waiting for a
		// dismissal/death.
		public static void StampDeed( Mobile henchman )
		{
			HenchmanItem deed = FindDeed( henchman );

			if ( deed == null || deed.Deleted )
				return;

			deed.HenchTimer = henchman.Fame;
			deed.HenchBandages = henchman.Hunger;
			deed.InvalidateProperties();
		}

		public static void CaptureGear( HenchmanItem deed, Mobile henchman )
		{
			if ( deed == null || henchman == null )
				return;

			if ( deed.HenchEquipment == null )
				deed.HenchEquipment = new List<Item>();

			foreach ( Item item in henchman.Items )
			{
				if ( IsEquipment( item ) && !deed.HenchEquipment.Contains( item ) )
					deed.HenchEquipment.Add( item );
			}
		}

		public static void EquipStoredGear( HenchmanItem deed, Mobile henchman )
		{
			if ( deed == null || henchman == null || deed.HenchEquipment == null )
				return;

			List<Item> gear = new List<Item>( deed.HenchEquipment );
			bool oldRestoring = m_RestoringGear;
			m_RestoringGear = true;

			try
			{
				for ( int i = 0; i < gear.Count; ++i )
				{
					Item item = gear[i];

					if ( item == null || item.Deleted || !IsEquipment( item ) )
						continue;

					// Only restore items that are still in our private stash.
					if ( item.Parent != null || item.HeldBy != null || item.Map != Map.Internal )
						continue;

					if ( henchman.FindItemOnLayer( item.Layer ) != null )
						continue;

					// Staves have their own OnEquip speech (mage eye crystals).
					// It is sent to the henchman, who has no client, so run the
					// weapon's equip logic (stat and mage-weapon bonuses) and
					// then attach the staff directly.
					if ( item is BaseWizardStaff || item is BaseGiftStave || item is BaseLevelStave )
					{
						item.OnEquip( henchman );
						henchman.AddItem( item );
						continue;
					}

					if ( !henchman.EquipItem( item ) )
					{
						// Fallback for legacy/over-requirement gear: attach it
						// anyway, but still run the item's own equip logic so its
						// stat bonuses are applied.
						item.OnEquip( henchman );
						henchman.AddItem( item );
					}
				}
			}
			finally
			{
				m_RestoringGear = oldRestoring;
			}
		}

		public static void StashGear( Mobile henchman )
		{
			if ( !( henchman is HenchmanFighter || henchman is HenchmanArcher || henchman is HenchmanWizard ) )
				return;

			HenchmanItem deed = FindDeed( henchman );
			if ( deed == null )
				return;

			if ( deed.HenchEquipment == null )
				deed.HenchEquipment = new List<Item>();

			List<Item> gear = new List<Item>( henchman.Items );
			Mobile oldStashing = m_StashingGear;
			m_StashingGear = henchman;

			try
			{
				for ( int i = 0; i < gear.Count; ++i )
				{
					Item item = gear[i];

					if ( !IsEquipment( item ) )
						continue;

					NormalizeLegacyGear( item );

					if ( !deed.HenchEquipment.Contains( item ) )
						deed.HenchEquipment.Add( item );

					item.Internalize();
				}
			}
			finally
			{
				m_StashingGear = oldStashing;
			}

			if ( deed.HenchEquipment.Count > 0 )
				deed.HenchGearMade = true;
		}

		// A henchman can also be deleted outside the release and death paths: the
		// five-second clean-up in each class's Deserialize (every shard restart
		// dismisses a summoned henchman) and a staff [remove. Those paths never
		// cleared the deed, which left HenchSerial pointing at a mobile that no
		// longer exists -- and because Serial.NewMobile starts again from the
		// lowest free serial after every restart, a later henchman could inherit
		// the stale number and FindDeed would return the wrong deed.
		public static void ClearDeedSerial( Mobile henchman )
		{
			if ( henchman == null )
				return;

			foreach ( Item item in World.Items.Values )
			{
				HenchmanItem deed = item as HenchmanItem;

				if ( deed == null || deed.Deleted || deed.HenchSerial != henchman.Serial )
					continue;

				deed.HenchSerial = 0;
				deed.Visible = true;
				deed.InvalidateProperties();
			}
		}

		public static void OnHenchmanEquipped( Mobile henchman, Item item )
		{
			if ( m_RestoringGear )
				return;

			if ( !IsEquipment( item ) )
				return;

			// The item is already attached, so the maxima include its pool
			// bonuses; keep the regen timers in step with them.
			RefreshEquipmentPools( henchman, false );

			HenchmanItem deed = FindDeed( henchman );
			if ( deed == null )
				return;

			if ( deed.HenchEquipment == null )
				deed.HenchEquipment = new List<Item>();

			if ( !deed.HenchEquipment.Contains( item ) )
				deed.HenchEquipment.Add( item );

			deed.HenchGearMade = true;
		}

		public static void OnHenchmanItemRemoved( Mobile henchman, Item item )
		{
			if ( m_StashingGear == henchman )
				return;

			if ( !IsEquipment( item ) )
				return;

			// The item is already detached, so the maxima no longer include its
			// pool bonuses; clamp any current value that is now too high.
			RefreshEquipmentPools( henchman, false );

			HenchmanItem deed = FindDeed( henchman );
			if ( deed == null || deed.HenchEquipment == null )
				return;

			deed.HenchEquipment.Remove( item );

			// An item that still exists was lifted or transferred by the player,
			// so the stash must stay empty if it is ever emptied (the anti-farm
			// guard). Item.Delete() sets the Deleted flag before it calls
			// RemoveItem, so a deleted item is gear that was destroyed while the
			// deed still owned it -- that may be rebuilt on the next summon.
			if ( !item.Deleted )
				deed.HenchGearTaken = true;
		}

		public static int GetHue( int nValue )
		{
			int Hue = 0;
			switch( nValue )
			{
				case 0: Hue = Utility.RandomNeutralHue(); break;
				case 1: Hue = Utility.RandomRedHue(); break;
				case 2: Hue = Utility.RandomBlueHue(); break;
				case 3: Hue = Utility.RandomGreenHue(); break;
				case 4: Hue = Utility.RandomYellowHue(); break;
				case 5: Hue = Utility.RandomSnakeHue(); break;
				case 6: Hue = Utility.RandomMetalHue(); break;
				case 7: Hue = Utility.RandomAnimalHue(); break;
				case 8: Hue = Utility.RandomSlimeHue(); break;
				case 9: Hue = Utility.RandomOrangeHue(); break;
				case 10: Hue = Utility.RandomPinkHue(); break;
				case 11: Hue = Utility.RandomDyedHue(); break;
				case 12: Hue = Utility.RandomList( 0x467E, 0x481, 0x482, 0x47F ); break;
				case 13: Hue = Utility.RandomList( 0x54B, 0x54C, 0x54D, 0x54E, 0x54F, 0x550, 0x4E7, 0x4E8, 0x4E9, 0x4EA, 0x4EB, 0x4EC ); break;
				case 14: Hue = Utility.RandomList( 0x551, 0x552, 0x553, 0x554, 0x555, 0x556, 0x4ED, 0x4EE, 0x4EF, 0x4F0, 0x4F1, 0x4F2 ); break;
				case 15: Hue = Utility.RandomList( 0x557, 0x558, 0x559, 0x55A, 0x55B, 0x55C, 0x4F3, 0x4F4, 0x4F5, 0x4F6, 0x4F7, 0x4F8 ); break;
				case 16: Hue = Utility.RandomList( 0x55D, 0x55E, 0x55F, 0x560, 0x561, 0x562, 0x4F9, 0x4FA, 0x4FB, 0x4FC, 0x4FD, 0x4FE ); break;
				case 17: Hue = Utility.RandomList( 0xB93, 0xB94, 0xB95, 0xB96, 0xB83 ); break;
				case 18: Hue = Utility.RandomList( 0x1, 0x497, 0x965, 0x966, 0x96B, 0x96C ); break;
			}
			return Hue;
		}
	}
}
