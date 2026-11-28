using System;
using Server;
using Server.Misc;
using Server.Mobiles;

namespace Server.Items
{
	public class MagicQuiver : BaseQuiver
	{
		// Hue the generated name line has always used. The loot namer (RandomThings)
		// always rewrites ColorHue1 when it renames an item, so this hue marks a name
		// that still belongs to the constructor's own prefix.
		private const string GeneratedNameHue = "5DAFE1";

		[Constructable]
		public MagicQuiver()
		{
			// The header is the quiver's own name, like every other item: the tier-coloured
			// rank line above Worth carries tier, material and type. This used to bake a
			// random adjective into ColorText1 ("amazing quiver"), which no other item type
			// did, so quivers alone showed a prefix the loot namer had never written.
			Name = "quiver";
			ColorHue1 = GeneratedNameHue;
			Hue = Utility.RandomColor(0);
		}

		public MagicQuiver( Serial serial ) : base( serial )
		{
		}

		public override void Serialize( GenericWriter writer )
		{
			base.Serialize( writer );
			writer.Write( (int) 1 ); // version
		}

		public override void Deserialize( GenericReader reader )
		{
			base.Deserialize( reader );
			int version = reader.ReadInt();

			DropGeneratedPrefix();
		}

		// Older quivers stored their baked prefix ("amazing quiver") in ColorText1.
		// Drop it so the header is the plain name again; a title the loot namer wrote
		// is kept, because that always replaces the construction hue above.
		private void DropGeneratedPrefix()
		{
			string text = ColorText1;

			if ( text == null || Name == null || ColorHue1 != GeneratedNameHue )
				return;

			if ( text == Name || text.EndsWith( " " + Name, StringComparison.Ordinal ) )
				ColorText1 = null;
		}
	}
}