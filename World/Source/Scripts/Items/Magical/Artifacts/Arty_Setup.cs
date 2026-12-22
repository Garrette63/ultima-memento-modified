using System;
using Server.Items;

namespace Server.Misc
{
	public class Arty
	{
		public static void ArtySetup( Item item, int pointsThatAreIgnored, string extra )
		{
			// points = points * 10;
			// points = 200 - points;
			// if ( points < 50 ){ points = 50; }
			int points = 200;

			if ( item is IGiftable )
			{
				var gift = (IGiftable)item;
				gift.Gifter = null;
				gift.How = "Unearthed by";
				gift.Points = points;
			}
		}

		public static void setArtifact( Item item )
		{
			if ( item.ArtifactLevel > (int)ArtifactLevel.None )
			{
				Type itemType = item.GetType();
				Item arty = null;

				if ( itemType != null )
				{
					arty = (Item)Activator.CreateInstance(itemType);

					// A name the player set (picker, engraving tools, branding iron,
					// or the temporary enchant name) is not part of the artefact's
					// template and must survive every lift; without this guard the
					// repair below reverted the rename the moment the item was moved.
					// A template that carries no name of its own never overwrites the
					// item's name either.
					if ( !TransmogrifyRegistry.IsRenamed( item ) && !string.IsNullOrEmpty( arty.Name ) )
						item.Name = arty.Name;

					if ( !MySettings.S_ChangeArtyLook )
					{
						if ( !(item is BaseQuiver) ){ item.ItemID = arty.ItemID; }
						item.Hue = arty.Hue;
					}

					arty.Delete();
				}
			}
		}
	}
}