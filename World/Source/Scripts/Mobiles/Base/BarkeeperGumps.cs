using System;
using System.Collections.Generic;
using System.Text;
using Server;
using Server.Gumps;
using Server.HuePickers;
using Server.Items;
using Server.Misc;
using Server.Mobiles;
using Server.Network;

namespace Server.Mobiles
{
	// Shared layout for the barkeep management and customization gumps. The frame,
	// title bar, option rows, colour swatches and paperdoll handling mirror
	// HenchmanCustomizeGumpBase so both NPC menu families look and behave the same.
	public abstract class BarkeeperGumpBase : Gump
	{
		protected Mobile m_From;
		protected PlayerBarkeeper m_Barkeeper;

		protected BarkeeperGumpBase( Mobile from, PlayerBarkeeper barkeeper ) : base( 50, 50 )
		{
			m_From = from;
			m_Barkeeper = barkeeper;

			Closable = true;
			Disposable = true;
			Dragable = true;
			Resizable = false;
		}

		protected bool IsValid()
		{
			return m_From != null && !m_From.Deleted && m_Barkeeper != null && !m_Barkeeper.Deleted && m_Barkeeper.IsOwner( m_From );
		}

		// Every response re-validates the barkeep, exactly as the henchman gumps do:
		// the NPC may have been dismissed, killed or handed over while the window was
		// open, and a stale gump must not edit somebody else's barkeep.
		protected bool CheckSender( NetState sender )
		{
			Mobile from = ( sender == null ? null : sender.Mobile );

			if ( from == null || from != m_From || !IsValid() )
			{
				CloseAll();
				return false;
			}

			return true;
		}

		public static void CloseAll( Mobile from )
		{
			if ( from == null || from.Deleted )
				return;

			from.CloseGump( typeof( BarkeeperGump ) );
			from.CloseGump( typeof( BarkeeperMessageGump ) );
			from.CloseGump( typeof( BarkeeperRumorGump ) );
			from.CloseGump( typeof( BarkeeperTipGump ) );
			from.CloseGump( typeof( BarkeeperDismissGump ) );
			from.CloseGump( typeof( BarkeeperCustomizeGump ) );
			from.CloseGump( typeof( BarkeeperAppearanceGump ) );
			from.CloseGump( typeof( BarkeeperNameGump ) );
			from.CloseGump( typeof( BarkeeperGenderGump ) );
			from.CloseGump( typeof( BarkeeperHairGump ) );
			from.CloseGump( typeof( BarkeeperBeardGump ) );
			from.CloseGump( typeof( BarkeeperSkinGump ) );
		}

		protected void CloseAll()
		{
			CloseAll( m_From );
		}

		protected void SendMain()
		{
			CloseAll();

			if ( IsValid() )
				m_From.SendGump( new BarkeeperGump( m_From, m_Barkeeper ) );
		}

		protected void SendMessageMenu()
		{
			CloseAll();

			if ( IsValid() )
				m_From.SendGump( new BarkeeperMessageGump( m_From, m_Barkeeper ) );
		}

		protected void SendCustomizeMenu()
		{
			CloseAll();

			if ( IsValid() )
				m_From.SendGump( new BarkeeperCustomizeGump( m_From, m_Barkeeper ) );
		}

		protected void SendAppearanceMenu()
		{
			CloseAll();

			if ( IsValid() )
				m_From.SendGump( new BarkeeperAppearanceGump( m_From, m_Barkeeper ) );
		}

		// Same dark vendor panel the henchman customization uses: 0x1453 frame, two
		// 0xA40 bands plus a gold title, and one footer band along the bottom.
		protected void RenderPanel( int width, int height, string title )
		{
			AddBackground( 0, 0, width, height, 0x1453 );
			AddImageTiled( 10, 10, width - 20, 20, 0xA40 );
			AddImageTiled( 10, 40, width - 20, height - 70, 0xA40 );
			AddImageTiled( 10, height - 30, width - 20, 20, 0xA40 );
			AddAlphaRegion( 10, 10, width - 20, height - 20 );

			AddHtml( 10, 12, width - 20, 18, "<CENTER><BASEFONT COLOR=#FFD700><BIG>" + title + "</BIG></BASEFONT></CENTER>", false, false );
		}

		// One menu row: the 0xFA5/0xFA7 arrow plus a white label, the same pair the
		// henchman menu uses.
		protected void AddOption( int x, int y, int buttonID, string label )
		{
			AddOption( x, y, buttonID, label, 280 );
		}

		protected void AddOption( int x, int y, int buttonID, string label, int width )
		{
			AddButton( x, y, 0xFA5, 0xFA7, buttonID, GumpButtonType.Reply, 0 );
			AddHtml( x + 35, y + 2, width, 18, "<BASEFONT COLOR=#FFFFFF>" + label + "</BASEFONT>", false, false );
		}

		protected void AddBackButton( int x, int y )
		{
			AddButton( x, y, 0xFA5, 0xFA7, 0, GumpButtonType.Reply, 0 );
			AddHtml( x + 35, y + 2, 100, 18, "<BASEFONT COLOR=#FFFFFF>BACK</BASEFONT>", false, false );
		}

		protected void AddInfoLine( int x, int y, int width, string text )
		{
			AddHtml( x, y, width, 40, "<CENTER><BASEFONT COLOR=#E4E377>" + text + "</BASEFONT></CENTER>", false, false );
		}

		// The data follows the henchman rules: both fields stop at 32 characters and
		// drop the characters the client would treat as markup. A literal & is not
		// stripped from the *labels* below, because TazUO does not decode &amp;.
		protected const int NameTitleMaxLength = 32;

		protected static string Sanitize( string text )
		{
			if ( string.IsNullOrEmpty( text ) )
				return "";

			StringBuilder builder = new StringBuilder( text.Length );

			for ( int i = 0; i < text.Length; ++i )
			{
				char c = text[i];

				if ( c == '<' || c == '>' || c == '&' || char.IsControl( c ) )
					continue;

				builder.Append( c );
			}

			string result = builder.ToString().Trim();

			if ( result.Length > NameTitleMaxLength )
				result = result.Substring( 0, NameTitleMaxLength ).Trim();

			return result;
		}

		// Player-written rumor and tip text is echoed back into the menus, where a raw
		// < or > would be read as markup, so those characters are removed before the
		// line is shortened to fit its row.
		protected static string SafeText( string text, int maxLength )
		{
			if ( string.IsNullOrEmpty( text ) )
				return "";

			StringBuilder builder = new StringBuilder( text.Length );

			for ( int i = 0; i < text.Length; ++i )
			{
				char c = text[i];

				if ( c == '<' || c == '>' || char.IsControl( c ) )
					continue;

				builder.Append( c );
			}

			string result = builder.ToString().Trim();

			if ( maxLength > 3 && result.Length > maxLength )
				result = result.Substring( 0, maxLength - 3 ).TrimEnd() + "...";

			return result;
		}

		protected static string DisplayName( Mobile m )
		{
			if ( m == null )
				return "";

			string name = Sanitize( m.Name );
			string title = Sanitize( m.Title );

			if ( !string.IsNullOrEmpty( title ) )
				return name + " " + title;

			return name;
		}

		// Mirrors HenchmanCustomizeGumpBase.ShowPaperdoll: the paperdoll window
		// belongs to the client, so the server can only ask for it with the paperdoll
		// packet (0x88). The "can lift" flag comes from AllowEquipFrom, which
		// PlayerBarkeeper now grants the owner so gear can be dragged on and off.
		public static void ShowPaperdoll( Mobile beholder, Mobile barkeeper )
		{
			if ( beholder == null || beholder.Deleted || beholder.NetState == null )
				return;

			if ( barkeeper == null || barkeeper.Deleted )
				return;

			beholder.Send( new DisplayPaperdoll( barkeeper, Titles.ComputeTitle( beholder, barkeeper ), barkeeper.AllowEquipFrom( beholder ) ) );

			if ( ObjectPropertyList.Enabled )
			{
				List<Item> items = barkeeper.Items;

				for ( int i = 0; i < items.Count; ++i )
					beholder.Send( items[i].OPLPacket );
			}
		}

		// A text entry is coloured with a hues.mul palette index, not with the
		// <BASEFONT COLOR=#RRGGBB> the rest of the gump uses; 2049 is the hues.mul
		// "Fade" white, so the typed name and title read white (see #226).
		protected const int WhiteTextHue = 2049;

		protected const int SwatchColumnWidth = 92;
		protected const int SwatchRowHeight = 24;
		protected const int SwatchLabelOffset = 24;

		protected void AddColorSwatch( int x, int y, int buttonID, int hue )
		{
			AddButton( x, y, 0xFA5, 0xFA7, buttonID, GumpButtonType.Reply, 0 );
			AddLabel( x + SwatchLabelOffset, y + 2, hue - 1, "*****" );
		}

		protected class StyleEntry
		{
			public int ItemID;
			public string Name;

			public StyleEntry( int itemID, string name )
			{
				ItemID = itemID;
				Name = name;
			}
		}

		protected static readonly StyleEntry[] HairStyles = new StyleEntry[]
		{
			new StyleEntry( 0x203B, "Short" ),
			new StyleEntry( 0x203C, "Long" ),
			new StyleEntry( 0x203D, "Ponytail" ),
			new StyleEntry( 0x2044, "Mohawk" ),
			new StyleEntry( 0x2045, "Pageboy" ),
			new StyleEntry( 0x204A, "Topknot" ),
			new StyleEntry( 0x2047, "Curly" ),
			new StyleEntry( 0x2048, "Receding" ),
			new StyleEntry( 0x2049, "2-Tails" ),
			new StyleEntry( 0, "Bald" )
		};

		protected static readonly StyleEntry[] BeardStyles = new StyleEntry[]
		{
			new StyleEntry( 0x2041, "Mustache" ),
			new StyleEntry( 0x203F, "Short Beard" ),
			new StyleEntry( 0x204B, "Short Beard & Mustache" ),
			new StyleEntry( 0x203E, "Long Beard" ),
			new StyleEntry( 0x204C, "Long Beard & Mustache" ),
			new StyleEntry( 0x2040, "Goatee" ),
			new StyleEntry( 0x204D, "Vandyke" ),
			new StyleEntry( 0, "None" )
		};

		// The 57 human skin hues (1002-1058) plus hue 2928, the same 58 swatches the
		// henchman skin panel offers.
		protected static readonly int[] SkinHues = CreateSkinHues();
		protected static readonly int[] HairHues = CreateHues( 1102, 48 );

		private static int[] CreateHues( int start, int count )
		{
			int[] hues = new int[count];

			for ( int i = 0; i < count; ++i )
				hues[i] = start + i;

			return hues;
		}

		private static int[] CreateSkinHues()
		{
			int[] humanHues = CreateHues( 1002, 57 );
			int[] hues = new int[humanHues.Length + 1];

			humanHues.CopyTo( hues, 0 );
			hues[humanHues.Length] = 2928;

			return hues;
		}
	}

	// The window the "Manage Barkeep" context entry opens.
	public class BarkeeperGump : BarkeeperGumpBase
	{
		public BarkeeperGump( Mobile from, PlayerBarkeeper barkeeper ) : base( from, barkeeper )
		{
			if ( !IsValid() )
				return;

			from.SendSound( 0x4A );

			// Five rows at the henchman 30px pitch end at y=235; the panel is 280 tall
			// so the last label keeps a clear gap above the footer band (250..270).
			RenderPanel( 370, 280, "BARKEEP CUSTOMIZATION" );

			AddInfoLine( 20, 42, 330, DisplayName( m_Barkeeper ) );

			AddOption( 20, 85, 1, "Message Control" );
			AddOption( 20, 115, 2, "Customize Your Barkeep" );
			AddOption( 20, 145, 4, "Relocate Barkeep" );
			AddOption( 20, 175, 5, "Vending " + ( m_Barkeeper.Vending ? "Enabled" : "Disabled" ) );
			// Dismiss sits last on purpose: it is the destructive option, so it is
			// kept at the bottom of the list, away from the everyday choices.
			AddOption( 20, 205, 3, "Dismiss Your Barkeep" );
		}

		public override void OnResponse( NetState sender, RelayInfo info )
		{
			if ( !CheckSender( sender ) )
				return;

			m_From.SendSound( 0x4A );

			switch ( info.ButtonID )
			{
				case 1:
				{
					SendMessageMenu();
					break;
				}
				case 2:
				{
					SendCustomizeMenu();
					break;
				}
				case 3:
				{
					CloseAll();
					m_From.SendGump( new BarkeeperDismissGump( m_From, m_Barkeeper ) );
					break;
				}
				case 4:
				{
					// The barkeep is moved onto the player's tile — only inside the
					// house land the lawn/yard tools allow — and the menu is sent again
					// so the new position can be checked straight away.
					m_Barkeeper.RelocateBarkeep( m_From );
					SendMain();
					break;
				}
				case 5:
				{
					// The label carries the new state, so the menu is rebuilt.
					m_Barkeeper.ToggleVending( m_From );
					SendMain();
					break;
				}
				default:
				{
					CloseAll();
					break;
				}
			}
		}
	}

	// The Message Control sub-menu. Its five rows sit 30px apart — the same row
	// pitch the henchman menu uses — so the new Chat Hue option fits without
	// pushing the BACK arrow into the footer band.
	public class BarkeeperMessageGump : BarkeeperGumpBase
	{
		public BarkeeperMessageGump( Mobile from, PlayerBarkeeper barkeeper ) : base( from, barkeeper )
		{
			if ( !IsValid() )
				return;

			from.SendSound( 0x4A );

			RenderPanel( 370, 340, "MESSAGE CONTROL" );

			AddOption( 20, 85, 1, "Add or change a message and keyword" );
			AddOption( 20, 115, 2, "Remove a message and keyword" );
			AddOption( 20, 145, 3, "Add or change the tip message" );
			AddOption( 20, 175, 4, "Delete the tip message" );
			AddOption( 20, 205, 5, "Chat hue" );

			AddBackButton( 20, 272 );
		}

		public override void OnResponse( NetState sender, RelayInfo info )
		{
			if ( !CheckSender( sender ) )
				return;

			m_From.SendSound( 0x4A );

			switch ( info.ButtonID )
			{
				case 1:
				{
					CloseAll();
					m_From.SendGump( new BarkeeperRumorGump( m_From, m_Barkeeper, false ) );
					break;
				}
				case 2:
				{
					CloseAll();
					m_From.SendGump( new BarkeeperRumorGump( m_From, m_Barkeeper, true ) );
					break;
				}
				case 3:
				{
					CloseAll();
					m_From.SendGump( new BarkeeperTipGump( m_From, m_Barkeeper, false ) );
					break;
				}
				case 4:
				{
					CloseAll();
					m_From.SendGump( new BarkeeperTipGump( m_From, m_Barkeeper, true ) );
					break;
				}
				case 5:
				{
					// Close the menu while the client hue picker is open; the
					// picker's response saves the colour and re-opens the menu.
					CloseAll();
					m_From.SendHuePicker( new ChatHuePicker( this ) );
					break;
				}
				default:
				{
					SendMain();
					break;
				}
			}
		}

		// Called once the chat colour is confirmed: the barkeep speaks one of the
		// same three lines the henchman customization speaks, so the player sees
		// the chosen hue in the NPC's own overhead text straight away.
		public void ApplyChatHue( int hue )
		{
			if ( !IsValid() )
			{
				CloseAll();
				return;
			}

			m_Barkeeper.EndChangeChatHue( m_From, hue );
			SendMessageMenu();
		}

		// Knives.Chat3.ColorsGump uses art 0x1018 for every chat colour; the client
		// clips the answer to the dyed range, which is the range SpeechHue uses.
		private class ChatHuePicker : HuePicker
		{
			private BarkeeperMessageGump m_Gump;

			public ChatHuePicker( BarkeeperMessageGump gump ) : base( 0x1018 )
			{
				m_Gump = gump;
			}

			public override void OnResponse( int hue )
			{
				if ( m_Gump != null )
					m_Gump.ApplyChatHue( hue );
			}
		}
	}

	// The three rumor slots. Clicking a row starts the two-step prompt flow the
	// barkeep already used (message, then keyword), or clears the slot when the
	// player came in from "Remove a message and keyword".
	public class BarkeeperRumorGump : BarkeeperGumpBase
	{
		private bool m_Remove;

		public BarkeeperRumorGump( Mobile from, PlayerBarkeeper barkeeper, bool remove ) : base( from, barkeeper )
		{
			m_Remove = remove;

			if ( !IsValid() )
				return;

			from.SendSound( 0x4A );

			RenderPanel( 600, 350, ( remove ? "REMOVE A MESSAGE" : "CHANGE A MESSAGE" ) );

			AddHtml( 20, 55, 560, 18, "<BASEFONT COLOR=#FFD700><B>Choose the message you would like to " + ( remove ? "remove" : "change" ) + ":</B></BASEFONT>", false, false );

			BarkeeperRumor[] rumors = m_Barkeeper.Rumors;

			for ( int i = 0; i < rumors.Length; ++i )
			{
				BarkeeperRumor rumor = rumors[i];
				int y = 85 + ( i * 72 );

				AddButton( 20, y, 0xFA5, 0xFA7, 1 + i, GumpButtonType.Reply, 0 );

				AddHtml( 55, y + 2, 120, 18, "<BASEFONT COLOR=#FFD700><B>Message " + ( i + 1 ) + "</B></BASEFONT>", false, false );

				string message = ( rumor == null || string.IsNullOrEmpty( rumor.Message ) ? "(no current message)" : SafeText( rumor.Message, 60 ) );
				AddHtml( 180, y + 2, 400, 18, "<BASEFONT COLOR=#FFFFFF>" + message + "</BASEFONT>", false, false );

				string keyword = ( rumor == null || string.IsNullOrEmpty( rumor.Keyword ) ? "(none)" : SafeText( rumor.Keyword, 40 ) );
				AddHtml( 55, y + 22, 520, 18, "<BASEFONT COLOR=#E4E377>Keyword: " + keyword + "</BASEFONT>", false, false );
			}

			AddBackButton( 20, 282 );
		}

		public override void OnResponse( NetState sender, RelayInfo info )
		{
			if ( !CheckSender( sender ) )
				return;

			if ( info.ButtonID == 0 )
			{
				SendMessageMenu();
				return;
			}

			int index = info.ButtonID - 1;

			if ( index < 0 || index >= m_Barkeeper.Rumors.Length )
			{
				SendMessageMenu();
				return;
			}

			if ( m_Remove )
			{
				m_Barkeeper.RemoveRumor( m_From, index );
				m_From.SendSound( 0x248 );

				// The slots are shown again so another message can be cleared.
				CloseAll();
				m_From.SendGump( new BarkeeperRumorGump( m_From, m_Barkeeper, true ) );
				return;
			}

			m_Barkeeper.BeginChangeRumor( m_From, index );
		}
	}

	// The single tip message the barkeep tells anyone who gives him a good tip.
	public class BarkeeperTipGump : BarkeeperGumpBase
	{
		private bool m_Remove;

		public BarkeeperTipGump( Mobile from, PlayerBarkeeper barkeeper, bool remove ) : base( from, barkeeper )
		{
			m_Remove = remove;

			if ( !IsValid() )
				return;

			from.SendSound( 0x4A );

			RenderPanel( 480, 260, ( remove ? "REMOVE TIP MESSAGE" : "TIP MESSAGE" ) );

			AddHtml( 20, 55, 440, 18, "<BASEFONT COLOR=#FFD700><B>Current message</B></BASEFONT>", false, false );

			string tip = m_Barkeeper.TipMessage;

			if ( string.IsNullOrEmpty( tip ) )
				tip = "(no current message)";

			AddHtml( 20, 75, 440, 40, "<BASEFONT COLOR=#FFFFFF>" + SafeText( tip, 120 ) + "</BASEFONT>", false, false );

			AddOption( 20, 130, 1, ( remove ? "Delete the tip message" : "Set a new tip message" ) );

			AddBackButton( 20, 190 );
		}

		public override void OnResponse( NetState sender, RelayInfo info )
		{
			if ( !CheckSender( sender ) )
				return;

			if ( info.ButtonID == 1 )
			{
				if ( m_Remove )
				{
					m_Barkeeper.RemoveTip( m_From );
					m_From.SendSound( 0x248 );
					SendMessageMenu();
				}
				else
				{
					m_Barkeeper.BeginChangeTip( m_From );
				}

				return;
			}

			SendMessageMenu();
		}
	}

	// The "Dismiss your barkeep" confirmation. Everything the barkeep is wearing or
	// carrying is destroyed with the NPC, hence the second line.
	public class BarkeeperDismissGump : BarkeeperGumpBase
	{
		public BarkeeperDismissGump( Mobile from, PlayerBarkeeper barkeeper ) : base( from, barkeeper )
		{
			if ( !IsValid() )
				return;

			from.SendSound( 0x4A );

			RenderPanel( 480, 280, "DISMISS YOUR BARKEEP" );

			AddHtml( 20, 60, 440, 18, "<CENTER><BASEFONT COLOR=#FFFFFF>Are you sure you want to dismiss your barkeeper?</BASEFONT></CENTER>", false, false );
			AddHtml( 20, 88, 440, 18, "<CENTER><BASEFONT COLOR=#FFD700>This will delete any items they have.</BASEFONT></CENTER>", false, false );

			AddOption( 60, 140, 1, "Yes", 140 );
			AddOption( 260, 140, 2, "No", 120 );

			AddBackButton( 20, 200 );
		}

		public override void OnResponse( NetState sender, RelayInfo info )
		{
			if ( !CheckSender( sender ) )
				return;

			if ( info.ButtonID == 1 )
			{
				CloseAll();
				m_Barkeeper.Dismiss();
				return;
			}

			SendMain();
		}
	}

	// The "Customize your barkeep" sub-menu: Name & Title, Appearance and Gender.
	// The paperdoll is requested as the menu opens so the player can watch the
	// changes land, exactly as the henchman customization does.
	public class BarkeeperCustomizeGump : BarkeeperGumpBase
	{
		public BarkeeperCustomizeGump( Mobile from, PlayerBarkeeper barkeeper ) : base( from, barkeeper )
		{
			if ( !IsValid() )
				return;

			from.SendSound( 0x4A );

			RenderPanel( 370, 250, "CUSTOMIZE YOUR BARKEEP" );

			AddInfoLine( 20, 42, 330, DisplayName( m_Barkeeper ) );

			AddOption( 20, 85, 1, "Name & Title" );
			AddOption( 20, 115, 2, "Appearance" );
			AddOption( 20, 145, 3, "Gender" );

			AddBackButton( 20, 180 );

			ShowPaperdoll( m_From, m_Barkeeper );
		}

		public override void OnResponse( NetState sender, RelayInfo info )
		{
			if ( !CheckSender( sender ) )
				return;

			m_From.SendSound( 0x4A );

			switch ( info.ButtonID )
			{
				case 1:
				{
					CloseAll();
					m_From.SendGump( new BarkeeperNameGump( m_From, m_Barkeeper ) );
					break;
				}
				case 2:
				{
					SendAppearanceMenu();
					break;
				}
				case 3:
				{
					CloseAll();
					m_From.SendGump( new BarkeeperGenderGump( m_From, m_Barkeeper ) );
					break;
				}
				default:
				{
					SendMain();
					break;
				}
			}
		}
	}

	// Appearance used to be the equipped-item vendor menu. It now only offers the
	// three body options, matching the henchman customization.
	public class BarkeeperAppearanceGump : BarkeeperGumpBase
	{
		public BarkeeperAppearanceGump( Mobile from, PlayerBarkeeper barkeeper ) : base( from, barkeeper )
		{
			if ( !IsValid() )
				return;

			from.SendSound( 0x4A );

			RenderPanel( 370, 250, "APPEARANCE" );

			AddInfoLine( 20, 42, 330, DisplayName( m_Barkeeper ) );

			int y = 85;

			AddOption( 20, y, 1, "Hairstyle" );
			y += 30;

			if ( !m_Barkeeper.Female )
			{
				AddOption( 20, y, 2, "Facial Hair" );
				y += 30;
			}

			AddOption( 20, y, 3, "Skin Tone" );

			AddBackButton( 20, 180 );

			ShowPaperdoll( m_From, m_Barkeeper );
		}

		public override void OnResponse( NetState sender, RelayInfo info )
		{
			if ( !CheckSender( sender ) )
				return;

			m_From.SendSound( 0x4A );

			switch ( info.ButtonID )
			{
				case 1:
				{
					CloseAll();
					m_From.SendGump( new BarkeeperHairGump( m_From, m_Barkeeper ) );
					break;
				}
				case 2:
				{
					if ( m_Barkeeper.Female )
					{
						SendAppearanceMenu();
						break;
					}

					CloseAll();
					m_From.SendGump( new BarkeeperBeardGump( m_From, m_Barkeeper ) );
					break;
				}
				case 3:
				{
					CloseAll();
					m_From.SendGump( new BarkeeperSkinGump( m_From, m_Barkeeper ) );
					break;
				}
				default:
				{
					SendCustomizeMenu();
					break;
				}
			}
		}
	}

	// Hairstyle and hair colour: the vendor styles plus Bald on the left, the 48
	// natural hair hues on the right, laid out exactly like the henchman hair panel.
	public class BarkeeperHairGump : BarkeeperGumpBase
	{
		public BarkeeperHairGump( Mobile from, PlayerBarkeeper barkeeper ) : base( from, barkeeper )
		{
			if ( !IsValid() )
				return;

			from.SendSound( 0x4A );

			RenderPanel( 580, 440, "HAIRSTYLE" );

			AddHtml( 20, 55, 110, 18, "<BASEFONT COLOR=#FFD700><B>Style</B></BASEFONT>", false, false );

			for ( int i = 0; i < HairStyles.Length; ++i )
			{
				int y = 80 + ( i * 24 );

				AddButton( 20, y, 0xFA5, 0xFA7, 100 + i, GumpButtonType.Reply, 0 );
				AddHtml( 55, y + 2, 110, 18, "<BASEFONT COLOR=#FFFFFF>" + HairStyles[i].Name + "</BASEFONT>", false, false );
			}

			AddHtml( 180, 55, 360, 18, "<BASEFONT COLOR=#FFD700><B>Color</B></BASEFONT>", false, false );

			for ( int i = 0; i < HairHues.Length; ++i )
			{
				int x = 180 + ( ( i % 4 ) * SwatchColumnWidth );
				int y = 80 + ( ( i / 4 ) * SwatchRowHeight );

				AddColorSwatch( x, y, 1000 + i, HairHues[i] );
			}

			AddBackButton( 20, 375 );
		}

		public override void OnResponse( NetState sender, RelayInfo info )
		{
			if ( !CheckSender( sender ) )
				return;

			if ( info.ButtonID == 0 )
			{
				SendAppearanceMenu();
				return;
			}

			if ( info.ButtonID >= 100 && info.ButtonID < 100 + HairStyles.Length )
			{
				int index = info.ButtonID - 100;

				m_Barkeeper.SetHair( HairStyles[index].ItemID, m_Barkeeper.HairHue );
				m_From.SendSound( 0x248 );
			}
			else if ( info.ButtonID >= 1000 && info.ButtonID < 1000 + HairHues.Length )
			{
				int index = info.ButtonID - 1000;

				m_Barkeeper.SetHair( m_Barkeeper.HairItemID, HairHues[index] );
				m_From.SendSound( 0x248 );
			}
			else
			{
				return;
			}

			SendAppearanceMenu();
		}
	}

	// Facial hair: the same styles and hues as the henchman beard panel. Female
	// barkeeps are not offered it, exactly as female henchmen are not.
	public class BarkeeperBeardGump : BarkeeperGumpBase
	{
		public BarkeeperBeardGump( Mobile from, PlayerBarkeeper barkeeper ) : base( from, barkeeper )
		{
			if ( !IsValid() || m_Barkeeper.Female )
				return;

			from.SendSound( 0x4A );

			RenderPanel( 680, 440, "FACIAL HAIR" );

			AddHtml( 20, 55, 110, 18, "<BASEFONT COLOR=#FFD700><B>Style</B></BASEFONT>", false, false );

			for ( int i = 0; i < BeardStyles.Length; ++i )
			{
				int y = 80 + ( i * 24 );

				AddButton( 20, y, 0xFA5, 0xFA7, 100 + i, GumpButtonType.Reply, 0 );
				AddHtml( 55, y + 2, 240, 18, "<BASEFONT COLOR=#FFFFFF>" + BeardStyles[i].Name + "</BASEFONT>", false, false );
			}

			AddHtml( 300, 55, 360, 18, "<BASEFONT COLOR=#FFD700><B>Color</B></BASEFONT>", false, false );

			for ( int i = 0; i < HairHues.Length; ++i )
			{
				int x = 300 + ( ( i % 4 ) * SwatchColumnWidth );
				int y = 80 + ( ( i / 4 ) * SwatchRowHeight );

				AddColorSwatch( x, y, 1000 + i, HairHues[i] );
			}

			AddBackButton( 20, 375 );
		}

		public override void OnResponse( NetState sender, RelayInfo info )
		{
			if ( !CheckSender( sender ) )
				return;

			if ( m_Barkeeper.Female )
			{
				SendAppearanceMenu();
				return;
			}

			if ( info.ButtonID == 0 )
			{
				SendAppearanceMenu();
				return;
			}

			if ( info.ButtonID >= 100 && info.ButtonID < 100 + BeardStyles.Length )
			{
				int index = info.ButtonID - 100;

				m_Barkeeper.SetFacialHair( BeardStyles[index].ItemID, m_Barkeeper.FacialHairHue );
				m_From.SendSound( 0x248 );
			}
			else if ( info.ButtonID >= 1000 && info.ButtonID < 1000 + HairHues.Length )
			{
				int index = info.ButtonID - 1000;

				m_Barkeeper.SetFacialHair( m_Barkeeper.FacialHairItemID, HairHues[index] );
				m_From.SendSound( 0x248 );
			}
			else
			{
				return;
			}

			SendAppearanceMenu();
		}
	}

	// Skin tone: the 58 human swatches, six per row, as on the henchman skin panel.
	public class BarkeeperSkinGump : BarkeeperGumpBase
	{
		public BarkeeperSkinGump( Mobile from, PlayerBarkeeper barkeeper ) : base( from, barkeeper )
		{
			if ( !IsValid() )
				return;

			from.SendSound( 0x4A );

			RenderPanel( 600, 380, "SKIN TONE" );

			for ( int i = 0; i < SkinHues.Length; ++i )
			{
				int x = 24 + ( ( i % 6 ) * SwatchColumnWidth );
				int y = 60 + ( ( i / 6 ) * SwatchRowHeight );

				AddColorSwatch( x, y, 1000 + i, SkinHues[i] );
			}

			AddBackButton( 20, 312 );
		}

		public override void OnResponse( NetState sender, RelayInfo info )
		{
			if ( !CheckSender( sender ) )
				return;

			if ( info.ButtonID == 0 )
			{
				SendAppearanceMenu();
				return;
			}

			if ( info.ButtonID < 1000 || info.ButtonID >= 1000 + SkinHues.Length )
			{
				SendAppearanceMenu();
				return;
			}

			int index = info.ButtonID - 1000;

			m_Barkeeper.SetSkin( SkinHues[index] );

			// A hue change makes the core remove and re-add the mobile, which closes
			// a non-player's paperdoll, so the window is requested again (#228).
			ShowPaperdoll( m_From, m_Barkeeper );
			m_From.SendSound( 0x248 );

			SendAppearanceMenu();
		}
	}

	// Gender selection. Unlike the old "Male / Female" toggle this no longer
	// renames the NPC — the name and title are only changed in the Name & Title
	// panel — and it refuses to strip female-only gear off a male body, just as
	// the henchman gender panel does.
	public class BarkeeperGenderGump : BarkeeperGumpBase
	{
		public BarkeeperGenderGump( Mobile from, PlayerBarkeeper barkeeper ) : base( from, barkeeper )
		{
			if ( !IsValid() )
				return;

			from.SendSound( 0x4A );

			RenderPanel( 370, 240, "GENDER" );

			AddInfoLine( 20, 60, 330, ( m_Barkeeper.Female ? "Female" : "Male" ) );

			AddOption( 20, 100, 1, "Male", 140 );
			AddOption( 200, 100, 2, "Female", 140 );

			AddBackButton( 20, 150 );
		}

		public override void OnResponse( NetState sender, RelayInfo info )
		{
			if ( !CheckSender( sender ) )
				return;

			if ( info.ButtonID == 1 || info.ButtonID == 2 )
			{
				bool female = ( info.ButtonID == 2 );

				if ( !m_Barkeeper.SetGender( m_From, female ) )
				{
					m_From.SendMessage( "Remove gender-specific gear before customizing gender." );
					CloseAll();
					m_From.SendGump( new BarkeeperGenderGump( m_From, m_Barkeeper ) );
					return;
				}

				// The body change makes the client rebuild the mobile, which closes
				// a non-player's paperdoll; request it again so the new gender shows.
				ShowPaperdoll( m_From, m_Barkeeper );
				m_From.SendSound( 0x248 );
			}

			SendCustomizeMenu();
		}
	}

	// Name & Title, the same two text entries (and the same 32-character limit and
	// white entry hue) as the henchman Name & Title panel.
	public class BarkeeperNameGump : BarkeeperGumpBase
	{
		public BarkeeperNameGump( Mobile from, PlayerBarkeeper barkeeper ) : base( from, barkeeper )
		{
			if ( !IsValid() )
				return;

			from.SendSound( 0x4A );

			RenderPanel( 480, 240, "NAME & TITLE" );

			AddHtml( 20, 60, 100, 18, "<BASEFONT COLOR=#FFFFFF>Name</BASEFONT>", false, false );
			AddTextEntry( 90, 58, 360, 22, WhiteTextHue, 1, m_Barkeeper.Name ?? "", NameTitleMaxLength );

			AddHtml( 20, 100, 100, 18, "<BASEFONT COLOR=#FFFFFF>Title</BASEFONT>", false, false );
			AddTextEntry( 90, 98, 360, 22, WhiteTextHue, 2, m_Barkeeper.Title ?? "", NameTitleMaxLength );

			AddOption( 20, 150, 1, "OK", 140 );

			AddButton( 300, 150, 0xFA5, 0xFA7, 0, GumpButtonType.Reply, 0 );
			AddHtml( 335, 152, 100, 18, "<BASEFONT COLOR=#FFFFFF>BACK</BASEFONT>", false, false );
		}

		public override void OnResponse( NetState sender, RelayInfo info )
		{
			if ( !CheckSender( sender ) )
				return;

			if ( info.ButtonID == 0 )
			{
				SendCustomizeMenu();
				return;
			}

			if ( info.ButtonID != 1 )
				return;

			TextRelay nameRelay = info.GetTextEntry( 1 );
			TextRelay titleRelay = info.GetTextEntry( 2 );

			string name = Sanitize( nameRelay == null ? "" : nameRelay.Text );
			string title = Sanitize( titleRelay == null ? "" : titleRelay.Text );

			if ( string.IsNullOrEmpty( name ) )
			{
				m_From.SendMessage( "A barkeep must have a name." );
				CloseAll();
				m_From.SendGump( new BarkeeperNameGump( m_From, m_Barkeeper ) );
				return;
			}

			m_Barkeeper.EndChangeName( m_From, name, title );

			// The paperdoll caption carries the name and title, so it is refreshed.
			ShowPaperdoll( m_From, m_Barkeeper );
			m_From.SendSound( 0x248 );

			SendCustomizeMenu();
		}
	}

}
