using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;
using Sandbox.UI;
using Dxura.RP.Game;
using Dxura.RP.Game.Addons;

/// <summary>
/// Point d'entrée. DXRP découvre cette classe grâce à [AddonService], la crée sur le serveur et la
/// réplique aux joueurs : elle porte donc toutes les communications entre le serveur et les joueurs.
/// </summary>
[AddonService]
public class UixService : Component, IGameEvents, Component.ISceneStage
{
	public UixHost Host;
	RealTimeUntil _nextTick;

	// Côté joueur.
	public UixView View;
	public UixAdminView Admin;
	public int AdminVersion;
	public bool AdminOpen;
	RealTimeUntil _nextHello;
	/// <summary>Case choisie dans la barre. Propre à l'écran du joueur : le serveur ne connaît que l'arme sortie.</summary>
	public int Selected;
	public float SelectedAt = -1000f;
	/// <summary>Inventaire affiché : les chiffres ne font que choisir une case.</summary>
	public bool MenuOpen;
	bool _scrolled;
	const float ScrollSettle = 0.2f;
	GameObject _ui;
	/// <summary>Sacs portés par tous les joueurs, tenus à jour par le serveur, y compris pour ceux qui arrivent ensuite.</summary>
	[Sync( SyncFlags.FromHost )] public string Worn { get; set; } = "";
	readonly UixWornPacks _wornPacks = new UixWornPacks();

	protected override void OnStart()
	{
		if ( Networking.IsHost )
		{
			StartHost( new UixDxrpGame() );
			Log.Info( "[Union csx] serveur d'inventaire actif" );
		}
	}

	public void StartHost( UixGame game )
	{
		if ( Host != null ) return;
		Host = new UixHost( game );
		Host.Changed = SendView;
	}

	protected override void OnUpdate()
	{
		if ( Host != null && _nextTick )
		{
			_nextTick = 1f;
			Host.Tick( RealTime.Now );
			ShareWorn();
		}
		if ( !HasScreen() ) return;
		EnsureUi();
		_wornPacks.Update( Scene, Worn );
		ReadWheel();
		// Menu refermé (I, croix) : le serveur arrête la fouille ou ferme l'étal.
		if ( !MenuOpen && View != null && (View.Ground != null || View.Shop != null) && _nextHello )
		{
			_nextHello = 0.5f;
			AskCloseBag();
		}
		// Redemandé jusqu'à réception : un joueur peut arriver avant que son inventaire soit chargé.
		if ( (View == null || !View.Ready) && _nextHello )
		{
			_nextHello = 2f;
			AskView();
		}
	}

	protected override void OnDestroy()
	{
		if ( Host != null )
		{
			Host.SaveAll();
			Host.RemoveSellers();
		}
		if ( _ui.IsValid() ) _ui.Destroy();
		_wornPacks.Clear();
	}

	void ShareWorn()
	{
		var worn = Host.WornPacks();
		if ( worn != Worn ) Worn = worn;
	}

	void IGameEvents.OnPlayerDisconnectHost( long steamId )
	{
		if ( Host != null ) Host.Close( steamId );
	}

	// DXRP a déjà retiré les armes du joueur. Une erreur ici ne doit pas interrompre la mort elle-même.
	void IGameEvents.OnPlayerKillHost( Player player )
	{
		if ( Host == null || !player.IsValid() ) return;
		try { Host.Died( player.SteamId ); }
		catch ( Exception e ) { Log.Error( $"[Union csx] Mort de {player.SteamId} : {e.Message}" ); }
	}

	// Début d'image, avant que DXRP ne lise ses propres touches d'équipement.
	void Component.ISceneStage.Start()
	{
		if ( !HasScreen() || View == null || !View.Ready ) return;
		bool typing = KeyUsed() && Typing();
		if ( !typing && Input.Keyboard.Pressed( "F7" ) ) ToggleAdmin();
		if ( !typing && Input.Keyboard.Pressed( "I" ) ) MenuOpen = !MenuOpen;
		// Alt + chiffre reste à DXRP, qui garde aussi ses touches quand il verrouille l'équipement (tables de jeu...).
		if ( Input.Keyboard.Down( "ALT" ) || Reserved() ) return;
		if ( !typing )
		{
			if ( Input.Keyboard.Pressed( "K" ) ) AskStore( View.Revision );
			for ( int i = 0; i < UixInventory.HandCount; i++ )
				if ( Input.Keyboard.Pressed( (i + 1).ToString() ) ) PressHand( i );
		}
		// L'inventaire est le seul à changer de case : DXRP ne voit ni les chiffres ni la molette.
		for ( int i = 1; i <= UixInventory.HandCount; i++ ) Input.Clear( "Slot" + i );
		Input.Clear( "SlotPrev" );
		Input.Clear( "SlotNext" );
	}

	static bool Reserved()
	{
		var me = Player.Local;
		return me.IsValid() && (me.CantSwitch || me.IsSeatHandsOnly);
	}

	static bool KeyUsed()
	{
		if ( Input.Keyboard.Pressed( "F7" ) || Input.Keyboard.Pressed( "K" ) || Input.Keyboard.Pressed( "I" ) ) return true;
		for ( int i = 1; i <= UixInventory.HandCount; i++ )
			if ( Input.Keyboard.Pressed( i.ToString() ) ) return true;
		return false;
	}

	public void ReadWheel()
	{
		if ( View == null || !View.Ready ) return;
		// Souris visible : la molette fait défiler un menu.
		if ( Input.MouseWheel.y != 0f && !MenuOpen && !Mouse.Active && !Reserved() ) Scroll( Input.MouseWheel.y > 0f ? -1 : 1 );
		if ( _scrolled && RealTime.Now - SelectedAt >= ScrollSettle ) ApplyScroll();
	}

	/// <summary>La barre bouge aussitôt ; le serveur n'est prévenu qu'une fois la molette arrêtée.</summary>
	public void Scroll( int step )
	{
		Select( (Selected + step + UixInventory.HandCount) % UixInventory.HandCount );
		_scrolled = true;
	}

	void ApplyScroll()
	{
		_scrolled = false;
		// Revenir sur la case de l'arme sortie ne doit pas la ranger.
		if ( !MenuOpen && Selected != View.Drawn ) Equip( Selected );
	}

	void Select( int index )
	{
		Selected = index;
		SelectedAt = RealTime.Now;
	}

	void Equip( int index )
	{
		if ( View.Hands[index] != null || View.Drawn >= 0 ) AskEquip( index, View.Revision );
	}

	/// <summary>Le joueur écrit-il ? Breen n'expose pas InputFocus : chat de DXRP, puis recherche d'un champ de texte actif.</summary>
	public bool Typing()
	{
		var me = Player.Local;
		if ( me.IsValid() && me.IsTyping ) return true;
		foreach ( var component in Scene.GetAllComponents<PanelComponent>() )
		{
			if ( !component.Panel.IsValid() ) continue;
			if ( component.Panel.Descendants.Any( x => x is TextEntry && x.HasFocus ) ) return true;
		}
		return false;
	}

	public void PressHand( int index )
	{
		if ( View == null || !View.Ready ) return;
		_scrolled = false;
		Select( index );
		if ( !MenuOpen ) Equip( index );
	}

	public void ToggleAdmin()
	{
		AdminOpen = !AdminOpen;
		if ( AdminOpen ) AskAdmin();
	}

	// Networking.IsDedicatedServer reste faux pendant le démarrage d'un serveur dédié : seul un joueur local prouve qu'il y a un écran.
	static bool HasScreen() => !Networking.IsDedicatedServer && Player.Local.IsValid();

	void EnsureUi()
	{
		if ( _ui.IsValid() ) return;
		Log.Info( "[Union csx] interface d'inventaire active" );
		_ui = new GameObject( true, "Union Inventory csx UI" );
		_ui.NetworkMode = NetworkMode.Never;
		_ui.Components.Create<ScreenPanel>().ZIndex = 100;
		_ui.Components.Create<UixHud>().Service = this;
	}

	// --- Joueur vers serveur. L'identité vient du réseau, jamais d'un paramètre envoyé par le joueur.

	/// <summary>
	/// Identifiant Steam d'une connexion, 0 si inconnu. Breen refuse SteamId.Value, les conversions et les comparaisons :
	/// le texte est le seul passage accepté (vérifié avec le moteur 26.12.26).
	/// </summary>
	public static long IdOf( Connection connection )
	{
		if ( connection == null ) return 0;
		return long.TryParse( connection.SteamId.ToString(), out var id ) ? id : 0;
	}

	static long CallerId() => IdOf( Rpc.Caller );

	[Rpc.Host]
	public void AskView()
	{
		if ( Host != null ) SendView( CallerId() );
	}

	[Rpc.Host]
	public void AskEquip( int index, int revision )
	{
		if ( Host != null ) Host.EquipHand( CallerId(), index, revision, RealTime.Now );
	}

	[Rpc.Host]
	public void AskStore( int revision )
	{
		if ( Host != null ) Host.StoreHeld( CallerId(), revision, RealTime.Now );
	}

	[Rpc.Host]
	public void AskMove( int request, int revision, int fromArea, int from, int toArea, int to, int count )
	{
		if ( Host != null ) Host.Move( CallerId(), request, revision, RealTime.Now, fromArea, from, toArea, to, count );
	}

	[Rpc.Host]
	public void AskDrop( int request, int revision, int area, int index )
	{
		if ( Host != null ) Host.Drop( CallerId(), request, revision, RealTime.Now, area, index );
	}

	[Rpc.Host]
	public void AskUse( int request, int revision, int area, int index )
	{
		if ( Host != null ) Host.Use( CallerId(), request, revision, RealTime.Now, area, index );
	}

	[Rpc.Host]
	public void AskDropPack( int request, int revision )
	{
		if ( Host != null ) Host.DropPack( CallerId(), request, revision, RealTime.Now );
	}

	[Rpc.Host]
	public void AskTakeBag( int request, int revision )
	{
		if ( Host != null ) Host.TakeBag( CallerId(), request, revision, RealTime.Now );
	}

	[Rpc.Host]
	public void AskCloseBag()
	{
		if ( Host != null ) Host.CloseBag( CallerId() );
	}

	[Rpc.Host]
	public void AskBuy( int request, int revision, string itemId, int count, int price, bool card )
	{
		if ( Host != null ) _ = Host.Buy( CallerId(), request, revision, RealTime.Now, itemId, count, price, card );
	}

	[Rpc.Host]
	public void AskBuyDirty( int request, int revision, string itemId, int count, int price )
	{
		if ( Host != null ) _ = Host.BuyDirty( CallerId(), request, revision, RealTime.Now, itemId, count, price );
	}

	[Rpc.Host]
	public void AskPrice( string itemId, int price )
	{
		if ( Host == null || Rpc.Caller == null ) return;
		var caller = Rpc.Caller;
		var view = Host.AdminSetPrice( CallerId(), caller.IsHost, itemId, price );
		using ( Rpc.FilterInclude( caller ) ) ReceiveAdmin( IdOf( caller ), Json.Serialize( view ) );
	}

	/// <summary>id vide : nouveau vendeur devant l'administrateur. Sinon, celui-ci y est déplacé.</summary>
	[Rpc.Host]
	public void AskPlaceSeller( string id )
	{
		if ( Host == null || Rpc.Caller == null ) return;
		var caller = Rpc.Caller;
		var view = Host.AdminPlaceSeller( CallerId(), caller.IsHost, id );
		using ( Rpc.FilterInclude( caller ) ) ReceiveAdmin( IdOf( caller ), Json.Serialize( view ) );
	}

	[Rpc.Host]
	public void AskPlaceBlackMarket()
	{
		if ( Host == null || Rpc.Caller == null ) return;
		var caller = Rpc.Caller;
		var view = Host.AdminPlaceBlackMarket( CallerId(), caller.IsHost );
		using ( Rpc.FilterInclude( caller ) ) ReceiveAdmin( IdOf( caller ), Json.Serialize( view ) );
	}

	[Rpc.Host]
	public void AskRemoveSeller( string id )
	{
		if ( Host == null || Rpc.Caller == null ) return;
		var caller = Rpc.Caller;
		var view = Host.AdminRemoveSeller( CallerId(), caller.IsHost, id );
		using ( Rpc.FilterInclude( caller ) ) ReceiveAdmin( IdOf( caller ), Json.Serialize( view ) );
	}

	/// <summary>id vide : nouveau coffre devant l'administrateur. Sinon, celui-ci y est déplacé ou remis.</summary>
	[Rpc.Host]
	public void AskPlaceChest( string id )
	{
		if ( Host == null || Rpc.Caller == null ) return;
		var caller = Rpc.Caller;
		var view = Host.AdminPlaceChest( CallerId(), caller.IsHost, id );
		using ( Rpc.FilterInclude( caller ) ) ReceiveAdmin( IdOf( caller ), Json.Serialize( view ) );
	}

	[Rpc.Host]
	public void AskRemoveChest( string id )
	{
		if ( Host == null || Rpc.Caller == null ) return;
		var caller = Rpc.Caller;
		var view = Host.AdminRemoveChest( CallerId(), caller.IsHost, id );
		using ( Rpc.FilterInclude( caller ) ) ReceiveAdmin( IdOf( caller ), Json.Serialize( view ) );
	}

	/// <summary>jobId vide : seul l'accès change. Sinon, ce métier est ajouté ou retiré.</summary>
	[Rpc.Host]
	public void AskChestAccess( string id, int access, string jobId )
	{
		if ( Host == null || Rpc.Caller == null ) return;
		var caller = Rpc.Caller;
		var view = Host.AdminSetChest( CallerId(), caller.IsHost, id, access, jobId );
		using ( Rpc.FilterInclude( caller ) ) ReceiveAdmin( IdOf( caller ), Json.Serialize( view ) );
	}

	[Rpc.Host]
	public void AskGround( bool items, int minutes, bool keep )
	{
		if ( Host == null || Rpc.Caller == null ) return;
		var caller = Rpc.Caller;
		var view = Host.AdminSetGround( CallerId(), caller.IsHost, items, minutes, keep );
		using ( Rpc.FilterInclude( caller ) ) ReceiveAdmin( IdOf( caller ), Json.Serialize( view ) );
	}

	[Rpc.Host]
	public void AskInfo( string itemId, int rarity, bool illegal )
	{
		if ( Host == null || Rpc.Caller == null ) return;
		var caller = Rpc.Caller;
		var view = Host.AdminSetInfo( CallerId(), caller.IsHost, itemId, rarity, illegal );
		using ( Rpc.FilterInclude( caller ) ) ReceiveAdmin( IdOf( caller ), Json.Serialize( view ) );
	}

	[Rpc.Host]
	public void AskGive( long target, string itemId )
	{
		if ( Host == null || Rpc.Caller == null ) return;
		var caller = Rpc.Caller;
		var view = Host.AdminGive( CallerId(), caller.IsHost, target, itemId );
		using ( Rpc.FilterInclude( caller ) ) ReceiveAdmin( IdOf( caller ), Json.Serialize( view ) );
	}

	/// <summary>Nom de l'arme DXRP tenue et rangeable, sinon null. Le serveur vérifie de son côté.</summary>
	public static string HeldLabel()
	{
		var me = Player.Local;
		if ( !me.IsValid() ) return null;
		var equipment = me.CurrentEquipment;
		if ( !equipment.IsValid() || !equipment.CanDrop || equipment.Resource == null || equipment.EquipmentId == Constants.HandsEquipmentId ) return null;
		return GameModeEquipmentDtoExtensions.DisplayName( equipment.Resource );
	}

	[Rpc.Host]
	public void AskAdmin()
	{
		if ( Host == null || Rpc.Caller == null ) return;
		var caller = Rpc.Caller;
		var view = Host.AdminView( CallerId(), caller.IsHost );
		using ( Rpc.FilterInclude( caller ) ) ReceiveAdmin( IdOf( caller ), Json.Serialize( view ) );
	}

	// --- Serveur vers un seul joueur. HostOnly : un joueur ne peut pas imiter le serveur.

	void SendView( long steamId )
	{
		ShareWorn();
		var connection = Connection.All.FirstOrDefault( x => IdOf( x ) == steamId );
		if ( connection == null ) return;
		using ( Rpc.FilterInclude( connection ) ) ReceiveView( steamId, Json.Serialize( Host.View( steamId ) ) );
	}

	bool IsForMe( long steamId ) => steamId > 0 && IdOf( Connection.Local ) == steamId;

	[Rpc.Broadcast( NetFlags.HostOnly )]
	public void ReceiveView( long steamId, string json )
	{
		if ( !IsForMe( steamId ) ) return;
		bool searching = View != null && (View.Ground != null || View.Shop != null);
		View = Json.Deserialize<UixView>( UixText.Translate( json, true ) );
		if ( !searching && (View.Ground != null || View.Shop != null) ) MenuOpen = true;
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	public void ReceiveAdmin( long steamId, string json )
	{
		if ( !IsForMe( steamId ) ) return;
		Admin = Json.Deserialize<UixAdminView>( UixText.Translate( json, true ) );
		AdminVersion++;
	}

	/// <summary>Message contenant un nom que le serveur n'a pas pu traduire.</summary>
	[Rpc.Broadcast( NetFlags.HostOnly )]
	public void ReceiveNotice( long steamId, string message, bool success )
	{
		if ( !IsForMe( steamId ) ) return;
		message = UixText.Translate( message, false );
		if ( success ) Notify.Success( message, 5f );
		else Notify.Error( message, 5f );
	}
}

/// <summary>
/// Un serveur dédié n'a pas les traductions : DXRP lui donne « #roleplay.job.citizen.name » au lieu de « Citoyen ».
/// Chaque joueur remplace donc ces repères dans ce qu'il reçoit, dans sa langue.
/// </summary>
public static class UixText
{
	static bool IsPart( char c ) => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-' || c == '.';

	public static string Translate( string text, bool json ) => Translate( text, json, x => LabelResolver.ResolveText( x ) );

	/// <param name="json">Le texte est du JSON : la traduction y est placée sans pouvoir en sortir.</param>
	public static string Translate( string text, bool json, Func<string, string> find )
	{
		if ( text == null || text.IndexOf( '#' ) < 0 ) return text;
		var result = new System.Text.StringBuilder();
		int i = 0;
		while ( i < text.Length )
		{
			int end = i + 1;
			if ( text[i] == '#' ) while ( end < text.Length && IsPart( text[end] ) ) end++;
			// Un point final appartient à la phrase, pas au repère.
			while ( end > i + 1 && text[end - 1] == '.' ) end--;
			var key = text.Substring( i + 1, end - i - 1 );
			var phrase = key.IndexOf( '.' ) > 0 ? find( "#" + key ) : null;
			if ( string.IsNullOrEmpty( phrase ) || phrase == key || phrase == "#" + key ) result.Append( text, i, end - i );
			else result.Append( json ? phrase.Replace( "\\", "\\\\" ).Replace( "\"", "\\\"" ).Replace( "\n", " " ).Replace( "\r", "" ).Replace( "\t", " " ) : phrase );
			i = end;
		}
		return result.ToString();
	}
}
