using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;
using Sandbox.UI;

// Interface construite en code : Breen ne prend pas en charge Razor.

/// <summary>Racine de l'affichage.</summary>
public class UixHud : PanelComponent
{
	public UixService Service;
	UixHudPanel _root;

	protected override void OnUpdate()
	{
		if ( !Panel.IsValid() || !Service.IsValid() ) return;
		if ( !_root.IsValid() )
		{
			_root = new UixHudPanel( Service );
			_root.Parent = Panel;
		}
	}
}

/// <summary>Petites aides pour créer des panneaux.</summary>
public static class UixMake
{
	public static Panel Box( Panel parent, string classes )
	{
		var panel = new Panel();
		panel.Parent = parent;
		panel.AddClass( classes );
		return panel;
	}

	public static Label Text( Panel parent, string classes, string text )
	{
		var label = new Label();
		label.Parent = parent;
		label.AddClass( classes );
		label.Text = text;
		return label;
	}

	public static Label Button( Panel parent, string classes, string text, Action pressed )
	{
		var button = Text( parent, "uix-button", text );
		if ( classes != "" ) button.AddClass( classes );
		button.AddEventListener( "onclick", pressed );
		return button;
	}

	public static void Icon( Panel parent, string classes, string path )
	{
		var image = new Image();
		image.Parent = parent;
		image.Texture = Texture.Load( path, false );
		image.AddClass( classes );
	}

	/// <summary>12500 devient « 12 500 $ ».</summary>
	public static string Money( long amount )
	{
		var digits = amount.ToString();
		for ( int i = digits.Length - 3; i > 0; i -= 3 ) digits = digits.Insert( i, " " );
		return digits + " $";
	}

	public static string Weight( int grams ) => grams >= 1000 ? $"{grams / 1000f:0.##} kg" : $"{grams} g";
}

/// <summary>Une case, de la grille ou de la barre. Le panneau dure : le recréer pendant un glisser l'interromprait.</summary>
public class UixSlotPanel : Panel
{
	readonly UixHudPanel _menu;
	readonly bool _bar;
	public readonly int Area;
	public readonly int Index;
	public UixSlot Item;
	string _shown;

	public UixSlotPanel( UixHudPanel menu, Panel parent, int area, int index, bool bar )
	{
		_menu = menu;
		Area = area;
		Index = index;
		_bar = bar;
		Parent = parent;
		AddClass( bar ? "hotbar-slot" : "slot" );
	}

	public void Show( UixSlot item, bool selected, bool active )
	{
		Item = item;
		SetClass( "selected", selected );
		SetClass( _bar ? "is-active" : "active-hand", active );
		SetClass( "empty", item == null );
		var state = (item == null ? "" : $"{item.Id}|{item.Label}|{item.Icon}|{item.Count}") + (active ? "|active" : "");
		if ( state == _shown ) return;
		_shown = state;
		DeleteChildren( true );
		if ( Area == UixArea.Hands ) UixMake.Text( this, _bar ? "hotbar-key" : "slot-key", (Index + 1).ToString() );
		if ( item == null ) return;
		bool icon = !string.IsNullOrEmpty( item.Icon );
		if ( icon ) UixMake.Icon( this, _bar ? "hotbar-image" : "item-image", item.Icon );
		if ( _bar )
		{
			if ( active ) UixMake.Text( this, "hotbar-name", item.Label );
			else if ( !icon ) UixMake.Text( this, "hotbar-fallback", item.Label );
		}
		else UixMake.Text( this, icon ? "slot-name" : "item-fallback", item.Label );
		UixMake.Text( this, _bar ? "hotbar-quantity" : "slot-quantity", $"{item.Count}x" );
	}

	bool Usable => Item != null && _menu.IsOpen;
	public override bool WantsDrag => Usable;
	public override bool HasTooltip => Usable && !_menu.Dragging;
	protected override Panel CreateTooltipPanel() => _menu.TooltipFor( Item );

	protected override void OnClick( MousePanelEvent e )
	{
		if ( !_menu.IsOpen ) return;
		_menu.Press( Area, Index );
		e.StopPropagation();
	}

	protected override void OnDoubleClick( MousePanelEvent e )
	{
		if ( !_menu.IsOpen ) return;
		_menu.UseSlot( Area, Index );
		e.StopPropagation();
	}

	protected override void OnDragStart( DragEvent e )
	{
		_menu.BeginDrag( Area, Index );
		_menu.MoveDrag( e.ScreenPosition, 0f );
	}

	protected override void OnDrag( DragEvent e ) =>
		_menu.MoveDrag( e.ScreenPosition, (e.ScreenPosition.y - e.ScreenGrabPosition.y) / ScaleToScreen );

	// Ne pas oublier l'objet ici : l'événement de dépôt arrive après la fin du glisser.
	protected override void OnDragEnd( DragEvent e ) => _menu.EndDrag();
	protected override void OnDragCancel( DragEvent e ) => _menu.CancelDrag();

	protected override void OnDrop( PanelEvent e )
	{
		_menu.DropOn( Area, Index );
		e.StopPropagation();
	}
}

/// <summary>Titre du sac porté : on le tire vers le bas pour jeter le sac entier.</summary>
public class UixPackHandle : Panel
{
	readonly UixHudPanel _menu;

	public UixPackHandle( UixHudPanel menu, Panel parent )
	{
		_menu = menu;
		Parent = parent;
		AddClass( "section-head pack-handle" );
	}

	public override bool WantsDrag => _menu.IsOpen;

	protected override void OnDragStart( DragEvent e )
	{
		_menu.BeginDrag( UixArea.Pack, UixHudPanel.WholePack );
		_menu.MoveDrag( e.ScreenPosition, 0f );
	}

	protected override void OnDrag( DragEvent e ) =>
		_menu.MoveDrag( e.ScreenPosition, (e.ScreenPosition.y - e.ScreenGrabPosition.y) / ScaleToScreen );

	protected override void OnDragEnd( DragEvent e ) => _menu.EndDrag();
	protected override void OnDragCancel( DragEvent e ) => _menu.CancelDrag();
}

public class UixDropZone : Panel
{
	readonly UixHudPanel _menu;

	public UixDropZone( UixHudPanel menu )
	{
		_menu = menu;
		Parent = menu;
		AddClass( "drop-zone" );
		UixMake.Text( this, "drop-text", "Relâcher ici pour jeter au sol" );
	}

	protected override void OnDrop( PanelEvent e )
	{
		_menu.DropOnGround();
		e.StopPropagation();
	}
}

/// <summary>Poids porté et limite, en grammes.</summary>
public class UixGauge : Panel
{
	readonly Label _text;
	readonly Panel _fill;

	public UixGauge( Panel parent )
	{
		Parent = parent;
		AddClass( "weight" );
		_text = UixMake.Text( this, "weight-text", "" );
		_fill = UixMake.Box( UixMake.Box( this, "weight-track" ), "weight-fill" );
	}

	public void Show( int weight, int max )
	{
		_text.Text = $"{weight / 1000f:0.#} / {max / 1000f:0.#} kg";
		_fill.Style.Width = Length.Percent( max <= 0 ? 0f : Math.Clamp( weight * 100f / max, 0f, 100f ) );
		SetClass( "full", max > 0 && weight >= max );
	}
}

/// <summary>Un article de l'étal.</summary>
public class UixOfferPanel : Panel
{
	readonly UixHudPanel _menu;
	public readonly UixOffer Offer;

	public UixOfferPanel( UixHudPanel menu, Panel parent, UixOffer offer )
	{
		_menu = menu;
		Offer = offer;
		Parent = parent;
		AddClass( "offer" );
		var picture = UixMake.Box( this, "offer-picture" );
		if ( !string.IsNullOrEmpty( offer.Item.Icon ) ) UixMake.Icon( picture, "offer-image", offer.Item.Icon );
		var text = UixMake.Box( this, "offer-text" );
		UixMake.Text( text, "offer-name rarity-" + offer.Item.Rarity, offer.Item.Label );
		UixMake.Text( text, "muted", offer.Item.Description );
		UixMake.Text( this, "offer-price", UixMake.Money( offer.Price ) );
	}

	public override bool HasTooltip => _menu.IsOpen;
	protected override Panel CreateTooltipPanel() => _menu.TooltipFor( Offer.Item );

	protected override void OnClick( MousePanelEvent e )
	{
		_menu.ChooseOffer( Offer.Item.Id );
		e.StopPropagation();
	}
}

/// <summary>Barre de 9 cases, inventaire et panel F7. N'affiche que ce que le serveur envoie et ne décide de rien.</summary>
public class UixHudPanel : Panel
{
	readonly UixService _service;
	readonly Panel _bar;
	readonly UixSlotPanel[] _barSlots;
	readonly UixSlotPanel[] _hands;
	readonly UixSlotPanel[] _pocket;
	readonly UixSlotPanel[] _pack;
	readonly UixSlotPanel[] _ground;
	readonly Label _packLabel;
	readonly Panel _groundPanel;
	readonly Label _groundLabel;
	readonly UixGauge _groundWeight;
	readonly Label _takeBag;

	readonly Panel _shopPanel;
	readonly Label _shopFunds;
	readonly Panel _offers;
	readonly Label _offerName;
	readonly Label _offerCount;
	readonly Label _offerTotal;
	readonly Label _payCash;
	readonly Label _payCard, _payDirty, _shopTitle;
	string _offersShown;
	string _offer;
	int _offerAmount = 1;

	/// <summary>Coffre dont les métiers sont affichés dans F7.</summary>
	string _chestJobs;
	/// <summary>Onglet de F7 : 0 joueurs, 1 objets, 2 vendeurs, 3 coffres.</summary>
	int _adminTab;
	readonly Label _hint;

	readonly Panel _window;
	readonly UixGauge _weight;
	readonly UixGauge _packWeight;
	readonly Panel _packSection;
	readonly Panel _heldSection;
	readonly Label _held;
	readonly Label _itemName;
	readonly Label _itemFacts;
	readonly Label _itemText;
	readonly Label _message;
	readonly Label _cancelMove;
	readonly Label _use;
	readonly Label _move;
	readonly Label _split;
	readonly Panel _dialog;
	readonly Label _splitCount;
	readonly UixDropZone _dropZone;
	Panel _ghost;

	readonly Panel _admin;
	readonly Label _adminNotice;
	readonly Panel _rows;
	readonly UixCatalog _catalog = new UixCatalog();
	long _giveTo;
	int _adminShown = -1;

	UixView _shown;
	bool _wasOpen;
	int _area = -1;
	int _index = -1;
	int _dragArea = -1;
	int _dragIndex = -1;
	int _dragRevision;
	bool _moving;
	int _moveCount;
	bool _splitOpen;
	int _splitValue = 1;
	int _request;
	int _pending;
	float _pendingSince;
	string _notice;
	float _noticeUntil;

	public bool IsOpen => _service.IsValid() && _service.MenuOpen && Ready;
	public bool Dragging => _ghost.IsValid();
	bool Ready => _service.View != null && _service.View.Ready;
	bool Busy => _pending != 0;

	public UixHudPanel( UixService service )
	{
		_service = service;
		StyleSheet.Parse( UixStyles.Sheet );
		AddClass( "uix-root" );

		// Le numéro de demande repart d'un nombre différent à chaque interface : une ancienne réponse ne peut pas correspondre.
		_request = (int)(RealTime.Now * 10f) + 1;

		_window = UixMake.Box( this, "dual-root dual-solo hidden" );
		var panel = UixMake.Box( _window, "panel left-panel" );
		var head = UixMake.Box( panel, "panel-header" );
		UixMake.Text( head, "heading", "Inventaire Joueur" );
		var tools = UixMake.Box( head, "header-tools" );
		_weight = new UixGauge( tools );
		UixMake.Button( tools, "header-button", "×", () => Close() );

		var body = UixMake.Box( panel, "panel-body" );
		UixMake.Text( UixMake.Box( body, "section-head" ), "section-label", "Mains" );
		_hands = Grid( body, "grid hands", UixArea.Hands, UixInventory.HandCount, false );
		UixMake.Text( UixMake.Box( body, "section-head" ), "section-label", "Poches" );
		_pocket = Grid( body, "grid", UixArea.Pocket, UixInventory.PocketCount, false );
		_packSection = UixMake.Box( body, "pack-section" );
		var packHead = new UixPackHandle( this, _packSection );
		_packLabel = UixMake.Text( packHead, "section-label", "Sac à dos" );
		_packWeight = new UixGauge( packHead );
		_pack = Grid( _packSection, "grid", UixArea.Pack, UixPacks.MaxSlots, false );

		_heldSection = UixMake.Box( panel, "details" );
		_held = UixMake.Text( _heldSection, "muted", "" );
		UixMake.Button( _heldSection, "small-button", "Mettre dans l'inventaire", () => { if ( Ready ) _service.AskStore( _service.View.Revision ); } );

		var details = UixMake.Box( panel, "details item-details" );
		_itemName = UixMake.Text( details, "item-name", "" );
		_itemFacts = UixMake.Text( details, "muted", "" );
		_itemText = UixMake.Text( details, "muted", "" );
		_message = UixMake.Text( details, "notice", "" );
		_cancelMove = UixMake.Button( details, "small-button", "Annuler", () => _moving = false );

		var actions = UixMake.Box( panel, "actions" );
		_use = UixMake.Button( actions, "action", "Utiliser", () => { if ( Current != null ) UseSlot( _area, _index ); } );
		_move = UixMake.Button( actions, "action", "Déplacer", () => { if ( Current != null ) StartMove( Current.Count ); } );
		_split = UixMake.Button( actions, "action", "Séparer", () => OpenSplit() );

		_groundPanel = UixMake.Box( _window, "panel right-panel hidden" );
		var groundHead = UixMake.Box( _groundPanel, "panel-header" );
		_groundLabel = UixMake.Text( groundHead, "heading", "" );
		_groundWeight = new UixGauge( UixMake.Box( groundHead, "header-tools" ) );
		_ground = Grid( UixMake.Box( _groundPanel, "panel-body" ), "grid", UixArea.Ground, UixPacks.MaxSlots, false );
		_takeBag = UixMake.Button( UixMake.Box( _groundPanel, "actions" ), "action", "Prendre le sac", () => TakeBag() );

		_shopPanel = UixMake.Box( _window, "panel right-panel shop hidden" );
		var shopHead = UixMake.Box( _shopPanel, "panel-header" );
		_shopTitle = UixMake.Text( shopHead, "heading", "Vendeur" );
		_shopFunds = UixMake.Text( UixMake.Box( shopHead, "header-tools" ), "weight-text", "" );
		_offers = UixMake.Box( _shopPanel, "panel-body offers" );
		var order = UixMake.Box( _shopPanel, "order" );
		_offerName = UixMake.Text( order, "item-name", "" );
		UixMake.Button( order, "step", "−", () => _offerAmount = Math.Max( 1, _offerAmount - 1 ) );
		_offerCount = UixMake.Text( order, "split-count", "1" );
		UixMake.Button( order, "step", "+", () => { var chosen = ChosenOffer(); if ( chosen != null ) _offerAmount = Math.Min( chosen.Max, _offerAmount + 1 ); } );
		_offerTotal = UixMake.Text( order, "offer-price", "" );
		var pay = UixMake.Box( _shopPanel, "actions" );
		_payCash = UixMake.Button( pay, "action", "Payer en liquide", () => Buy( false ) );
		_payCard = UixMake.Button( pay, "action", "Payer par la banque", () => Buy( true ) );
		_payDirty = UixMake.Button( pay, "action", "Payer en argent sale", () => BuyDirty() );

		_dialog = UixMake.Box( this, "dialog hidden" );
		UixMake.Text( _dialog, "item-name", "Séparer la pile" );
		var counter = UixMake.Box( _dialog, "split-controls" );
		UixMake.Button( counter, "", "−", () => _splitValue = Math.Max( 1, _splitValue - 1 ) );
		_splitCount = UixMake.Text( counter, "split-count", "1" );
		UixMake.Button( counter, "", "+", () => { if ( Current != null ) _splitValue = Math.Min( Current.Count - 1, _splitValue + 1 ); } );
		var choices = UixMake.Box( _dialog, "split-controls" );
		UixMake.Button( choices, "", "Choisir la case", () => { _splitOpen = false; StartMove( _splitValue ); } );
		UixMake.Button( choices, "", "Annuler", () => _splitOpen = false );

		Fit( _pack, null );
		Fit( _ground, null );

		_dropZone = new UixDropZone( this );
		_hint = UixMake.Text( this, "hint", "" );
		_bar = UixMake.Box( UixMake.Box( this, "uix-bar" ), "hotbar" );
		_barSlots = Slots( _bar, UixArea.Hands, UixInventory.HandCount, true );

		_admin = UixMake.Box( this, "uix-admin" );
		var adminHead = UixMake.Box( _admin, "panel-header" );
		_adminNotice = UixMake.Text( adminHead, "heading", "" );
		var buttons = UixMake.Box( adminHead, "uix-buttons" );
		UixMake.Button( buttons, "", "Joueurs", () => { _adminTab = 0; _adminShown = -1; } );
		UixMake.Button( buttons, "", "Objets", () => { _adminTab = 1; _adminShown = -1; } );
		UixMake.Button( buttons, "", "Vendeurs", () => { _adminTab = 2; _adminShown = -1; } );
		UixMake.Button( buttons, "", "Coffres", () => { _adminTab = 3; _adminShown = -1; } );
		UixMake.Button( buttons, "", "Au sol", () => { _adminTab = 4; _adminShown = -1; } );
		UixMake.Button( buttons, "", "Actualiser", () => _service.AskAdmin() );
		UixMake.Button( buttons, "", "Fermer", () => _service.ToggleAdmin() );
		_rows = UixMake.Box( _admin, "uix-rows" );
	}

	UixSlotPanel[] Grid( Panel parent, string classes, int area, int count, bool bar ) => Slots( UixMake.Box( parent, classes ), area, count, bar );

	UixSlotPanel[] Slots( Panel parent, int area, int count, bool bar )
	{
		var slots = new UixSlotPanel[count];
		for ( int i = 0; i < count; i++ ) slots[i] = new UixSlotPanel( this, parent, area, i, bar );
		return slots;
	}

	/// <summary>Numéro de case qui désigne le sac porté lui-même.</summary>
	public const int WholePack = -2;

	public UixSlot At( int area, int index )
	{
		if ( !Ready ) return null;
		if ( area == UixArea.Pack && index == WholePack )
			return _service.View.Pack == null ? null : new UixSlot { Label = _service.View.PackLabel, Icon = "icons/backpack.png", Count = 1 };
		var slots = area == UixArea.Hands ? _service.View.Hands : area == UixArea.Pocket ? _service.View.Pocket : area == UixArea.Pack ? _service.View.Pack
			: area == UixArea.Ground ? _service.View.Ground : null;
		return slots != null && index >= 0 && index < slots.Length ? slots[index] : null;
	}

	UixSlot Current => At( _area, _index );

	void Say( string message )
	{
		_notice = message;
		_noticeUntil = RealTime.Now + 3f;
	}

	void ClearSelection()
	{
		_area = _index = -1;
		_moving = _splitOpen = false;
	}

	void Close()
	{
		_service.MenuOpen = false;
	}

	// --- Demandes au serveur : une seule à la fois.

	int NextRequest()
	{
		_pending = ++_request;
		_pendingSince = RealTime.Now;
		return _pending;
	}

	void ReadAnswer()
	{
		if ( !Busy ) return;
		if ( Ready && _service.View.Ack == _pending )
		{
			_pending = 0;
			if ( !string.IsNullOrEmpty( _service.View.Message ) ) Say( _service.View.Message );
			return;
		}
		if ( RealTime.Now - _pendingSince <= 5f ) return;
		_pending = 0;
		Say( "Aucune réponse du serveur. Vérifie la case avant de réessayer." );
		_service.AskView();
	}

	public void UseSlot( int area, int index )
	{
		if ( Busy || At( area, index ) == null ) return;
		ClearSelection();
		_service.AskUse( NextRequest(), _service.View.Revision, area, index );
	}

	void TakeBag()
	{
		if ( Busy || !Ready || _service.View.Ground == null || _service.View.GroundIsChest || _service.View.Pack != null ) return;
		ClearSelection();
		_service.AskTakeBag( NextRequest(), _service.View.Revision );
	}

	// --- Vendeur.

	UixOffer ChosenOffer() => Ready && _service.View.Shop != null ? _service.View.Shop.Offers.FirstOrDefault( x => x.Item.Id == _offer ) : null;

	public void ChooseOffer( string itemId )
	{
		if ( _offer != itemId ) _offerAmount = 1;
		_offer = itemId;
	}

	public void Buy( bool card )
	{
		var chosen = ChosenOffer();
		if ( Busy || chosen == null ) return;
		ClearSelection();
		_service.AskBuy( NextRequest(), _service.View.Revision, chosen.Item.Id, _offerAmount, chosen.Price, card );
	}

	public void BuyDirty()
	{
		var chosen = ChosenOffer();
		if ( Busy || chosen == null ) return;
		ClearSelection();
		_service.AskBuyDirty( NextRequest(), _service.View.Revision, chosen.Item.Id, _offerAmount, chosen.Price );
	}

	void ShowShop()
	{
		var shop = Ready ? _shown.Shop : null;
		_shopPanel.SetClass( "hidden", shop == null );
		if ( shop == null ) { _offer = null; return; }
		_shopTitle.Text = shop.Black ? "Marché noir" : "Vendeur";
		_shopFunds.Text = $"Liquide {UixMake.Money( shop.Cash )} · " + (shop.Black ? $"Argent sale {UixMake.Money( shop.Dirty )}" : $"Banque {UixMake.Money( shop.Bank )}");
		_payCard.SetClass( "hidden", shop.Black );
		_payDirty.SetClass( "hidden", !shop.Black );
		// Recréer les lignes remettrait la liste en haut : seulement si l'étal a changé.
		var key = string.Join( "|", shop.Offers.Select( x => $"{x.Item.Id}:{x.Price}:{x.Item.Rarity}:{x.Item.Illegal}" ) );
		if ( _offersShown != key )
		{
			_offersShown = key;
			_offers.DeleteChildren( true );
			foreach ( var offer in shop.Offers ) new UixOfferPanel( this, _offers, offer );
			if ( shop.Offers.Count == 0 ) UixMake.Text( _offers, "muted", "Rien en vente. Un administrateur règle les prix dans F7, onglet Objets." );
		}
		foreach ( var child in _offers.Children )
			if ( child is UixOfferPanel line ) line.SetClass( "selected", line.Offer.Item.Id == _offer );
		var chosen = ChosenOffer();
		if ( chosen != null ) _offerAmount = Math.Clamp( _offerAmount, 1, chosen.Max );
		long total = chosen == null ? 0 : (long)chosen.Price * _offerAmount;
		_offerName.Text = chosen == null ? "Choisis un article" : chosen.Item.Label;
		_offerCount.Text = chosen == null ? "-" : _offerAmount.ToString();
		_offerTotal.Text = chosen == null ? "" : UixMake.Money( total );
		_payCash.SetClass( "disabled", Busy || chosen == null || total > shop.Cash );
		_payCard.SetClass( "disabled", Busy || chosen == null || total > shop.Bank );
		_payDirty.SetClass( "disabled", Busy || chosen == null || total > shop.Dirty );
	}

	void Send( int fromArea, int from, int toArea, int to, int count )
	{
		ClearSelection();
		if ( fromArea == toArea && from == to ) return;
		_service.AskMove( NextRequest(), _service.View.Revision, fromArea, from, toArea, to, count );
	}

	// --- Souris.

	/// <summary>Clic sur une case : la choisit, ou termine un déplacement commencé avec le bouton.</summary>
	public void Press( int area, int index )
	{
		if ( Busy ) return;
		if ( _moving && Current != null )
		{
			Send( _area, _index, area, index, _moveCount );
			return;
		}
		ClearSelection();
		_notice = null;
		if ( At( area, index ) == null ) return;
		_area = area;
		_index = index;
	}

	void StartMove( int count )
	{
		if ( Busy || Current == null ) return;
		_moving = true;
		_moveCount = count;
		_notice = null;
	}

	void OpenSplit()
	{
		if ( Busy || Current == null || !Current.CanSplit || Current.Count < 2 ) return;
		_splitValue = 1;
		_splitOpen = true;
	}

	public void BeginDrag( int area, int index )
	{
		CancelDrag();
		if ( Busy || At( area, index ) == null ) return;
		ClearSelection();
		_dragArea = area;
		_dragIndex = index;
		_dragRevision = _service.View.Revision;
	}

	/// <summary>Montre l'objet sous la souris, et la zone de jet quand il est tiré vers le bas.</summary>
	public void MoveDrag( Vector2 screen, float down )
	{
		var item = At( _dragArea, _dragIndex );
		if ( item == null || !IsOpen ) { EndDrag(); return; }
		if ( !_ghost.IsValid() )
		{
			_ghost = UixMake.Box( this, "drag-ghost" );
			if ( !string.IsNullOrEmpty( item.Icon ) ) UixMake.Icon( _ghost, "ghost-image", item.Icon );
			else UixMake.Text( _ghost, "ghost-name", item.Label );
			if ( item.Count > 1 ) UixMake.Text( _ghost, "ghost-quantity", $"{item.Count}x" );
		}
		_ghost.Style.Left = Length.Pixels( screen.x * ScaleFromScreen );
		_ghost.Style.Top = Length.Pixels( screen.y * ScaleFromScreen );
		_dropZone.SetClass( "is-visible", down > 40f && _dragArea != UixArea.Ground );
	}

	public void EndDrag()
	{
		_dropZone.SetClass( "is-visible", false );
		if ( _ghost.IsValid() ) _ghost.Delete( true );
		_ghost = null;
	}

	public void CancelDrag()
	{
		EndDrag();
		_dragArea = _dragIndex = -1;
	}

	// Rend la case d'où vient l'objet tiré, ou null si elle a pu changer entre-temps.
	UixSlot TakeDragged( out int area, out int index )
	{
		area = _dragArea;
		index = _dragIndex;
		var item = At( area, index );
		CancelDrag();
		if ( item == null || Busy ) return null;
		if ( _service.View.Revision == _dragRevision ) return item;
		Say( "L'inventaire a changé. Déplacement annulé." );
		return null;
	}

	public void DropOn( int area, int index )
	{
		var item = TakeDragged( out var fromArea, out var from );
		if ( item == null ) return;
		if ( from == WholePack ) { Say( "Tire le sac vers le bas pour le jeter." ); return; }
		Send( fromArea, from, area, index, item.Count );
	}

	public void DropOnGround()
	{
		if ( TakeDragged( out var area, out var index ) == null ) return;
		if ( index == WholePack ) _service.AskDropPack( NextRequest(), _service.View.Revision );
		else _service.AskDrop( NextRequest(), _service.View.Revision, area, index );
	}

	public Panel TooltipFor( UixSlot item )
	{
		if ( item == null ) return null;
		var tip = UixMake.Box( this, "item-tooltip" );
		UixMake.Text( tip, "tooltip-name rarity-" + item.Rarity, item.Label );
		UixMake.Text( tip, "tooltip-rarity rarity-" + item.Rarity, UixRarity.Name( item.Rarity ) );
		if ( !string.IsNullOrEmpty( item.Category ) ) UixMake.Text( tip, "tooltip-category", item.Category );
		if ( !string.IsNullOrEmpty( item.Description ) ) UixMake.Text( tip, "tooltip-text", item.Description );
		TooltipRow( tip, "Statut", item.Illegal ? "Illégal" : "Légal" ).AddClass( item.Illegal ? "illegal" : "legal" );
		TooltipRow( tip, "Poids unitaire", UixMake.Weight( item.Weight ) );
		if ( item.Count > 1 ) TooltipRow( tip, $"Poids des {item.Count}", UixMake.Weight( item.Weight * item.Count ) );
		return tip;
	}

	static Panel TooltipRow( Panel tip, string name, string value )
	{
		var row = UixMake.Box( tip, "tooltip-row" );
		UixMake.Text( row, "tooltip-key", name );
		UixMake.Text( row, "tooltip-value", value );
		return row;
	}

	// --- Affichage.

	public override void Tick()
	{
		if ( !_service.IsValid() ) return;
		// Le curseur apparaît de lui-même dès qu'un panneau cliquable est affiché ; MouseVisibility n'existe pas dans un script.
		Refresh();
	}

	static void Write( Label label, string text )
	{
		label.Text = text ?? "";
		label.SetClass( "hidden", string.IsNullOrEmpty( text ) );
	}

	public void Refresh()
	{
		ReadAnswer();
		if ( _wasOpen && !IsOpen ) { ClearSelection(); CancelDrag(); _notice = null; }
		_wasOpen = IsOpen;
		if ( _notice != null && RealTime.Now >= _noticeUntil ) _notice = null;
		if ( _shown != _service.View )
		{
			var before = _shown;
			_shown = _service.View;
			// La case choisie n'est plus la même : la désélectionner évite d'agir sur un autre objet.
			if ( before != null && Ready && before.Revision != _shown.Revision ) ClearSelection();
			if ( Ready )
			{
				_weight.Show( _shown.Weight, _shown.MaxWeight );
				_packWeight.Show( _shown.PackWeight, _shown.PackMaxWeight );
				_packLabel.Text = _shown.PackLabel ?? "Sac à dos";
				_groundWeight.Show( _shown.GroundWeight, _shown.GroundMaxWeight );
				_groundLabel.Text = _shown.GroundIsChest ? _shown.GroundLabel : $"Fouille : {_shown.GroundLabel}";
				Fit( _pack, _shown.Pack );
				Fit( _ground, _shown.Ground );
			}
		}
		ShowSlots( _barSlots );
		ShowSlots( _hands );
		ShowSlots( _pocket );
		ShowSlots( _pack );
		ShowSlots( _ground );
		bool searching = Ready && _shown.Ground != null;
		bool shopping = Ready && _shown.Shop != null;
		_window.SetClass( "dual-solo", !searching && !shopping );
		_window.SetClass( "dual-open", searching || shopping );
		ShowShop();
		_groundPanel.SetClass( "hidden", !searching );
		_takeBag.SetClass( "hidden", searching && _shown.GroundIsChest );
		_takeBag.SetClass( "disabled", Busy || !searching || _shown.Pack != null );
		_bar.SetClass( "is-visible", Ready && (IsOpen || RealTime.Now - _service.SelectedAt < 2.5f) );
		_bar.SetClass( "interactive", IsOpen );
		_window.SetClass( "hidden", !IsOpen );
		_dialog.SetClass( "hidden", !IsOpen || !_splitOpen );
		_splitCount.Text = _splitValue.ToString();
		_packSection.SetClass( "hidden", !Ready || _shown.Pack == null );
		Write( _hint, IsOpen ? "" : Ready ? "I · Inventaire" : _shown == null ? "" : _shown.Notice );
		if ( IsOpen ) ShowDetails();
		ShowAdmin();
	}

	/// <summary>Un sac a 6, 12 ou 24 places : les cases en trop sont masquées.</summary>
	static void Fit( UixSlotPanel[] slots, UixSlot[] content )
	{
		foreach ( var slot in slots ) slot.SetClass( "hidden", content == null || slot.Index >= content.Length );
	}

	void ShowSlots( UixSlotPanel[] slots )
	{
		foreach ( var slot in slots )
			slot.Show( At( slot.Area, slot.Index ), slot.Area == _area && slot.Index == _index, slot.Area == UixArea.Hands && slot.Index == _service.Selected );
	}

	void ShowDetails()
	{
		var held = UixService.HeldLabel();
		_heldSection.SetClass( "hidden", held == null );
		if ( held != null ) _held.Text = $"En main : {held}";
		var item = Current;
		Write( _itemName, item == null ? "" : $"{item.Label} · {item.Count}x" );
		Write( _itemFacts, item != null ? $"{UixRarity.Name( item.Rarity )} · {(item.Illegal ? "Illégal" : "Légal")} · {item.Category} · {item.Weight} g / unité · pile de {item.MaxStack} max"
			: _notice == null ? "Sélectionne un objet pour voir ses détails, ou tire-le vers le bas pour le jeter. Le sac se tire par son titre." : "" );
		Write( _itemText, item == null ? "" : item.Description );
		Write( _message, _moving ? "Choisis une case de destination." : _notice );
		_cancelMove.SetClass( "hidden", !_moving );
		_use.Text = _area == UixArea.Ground ? "Prendre" : "Utiliser";
		_use.SetClass( "disabled", Busy || item == null || (!item.Usable && _area != UixArea.Ground) );
		_move.SetClass( "disabled", Busy || item == null );
		_split.SetClass( "disabled", Busy || item == null || !item.CanSplit || item.Count < 2 );
	}

	void ShowAdmin()
	{
		_admin.SetClass( "open", _service.AdminOpen && _service.Admin != null );
		if ( _adminShown == _service.AdminVersion ) return;
		_adminShown = _service.AdminVersion;
		_rows.DeleteChildren( true );
		var view = _service.Admin;
		_adminNotice.Text = view == null ? "" : "Inventaires Union - " + view.Notice;
		if ( view == null || !view.Allowed ) return;
		if ( _adminTab == 1 ) { ShowAdminItems( view ); return; }
		if ( _adminTab == 2 ) { ShowAdminSellers( view ); return; }
		if ( _adminTab == 3 ) { ShowAdminChests( view ); return; }
		if ( _adminTab == 4 ) { ShowAdminGround( view ); return; }
		foreach ( var player in view.Players )
		{
			long id = player.SteamId;
			var row = UixMake.Box( _rows, "uix-row" );
			UixMake.Text( row, "cell", player.Name );
			UixMake.Text( row, "cell", $"{player.Used}/{player.Total} cases" );
			UixMake.Text( row, "cell", string.IsNullOrEmpty( player.Drawn ) ? "-" : player.Drawn );
			UixMake.Text( row, "cell", player.State );
			UixMake.Button( row, "", "Donner", () => { _giveTo = _giveTo == id ? 0 : id; _adminShown = -1; } );
			if ( _giveTo != id ) continue;
			var give = UixMake.Box( _rows, "uix-give" );
			foreach ( var item in _catalog.Items )
			{
				var itemId = item.Id;
				UixMake.Button( give, "", item.Label, () => _service.AskGive( id, itemId ) );
			}
		}
	}

	/// <summary>Un clic passe à la rareté suivante, ou change légal / illégal.</summary>
	void ShowAdminItems( UixAdminView view )
	{
		foreach ( var item in view.Items )
		{
			var id = item.Id;
			int rarity = item.Rarity;
			bool illegal = item.Illegal;
			var row = UixMake.Box( _rows, "uix-row" );
			UixMake.Text( row, "cell wide", item.Label );
			UixMake.Button( row, "rarity-" + rarity, UixRarity.Name( rarity ), () => _service.AskInfo( id, (rarity + 1) % UixRarity.Count, illegal ) );
			UixMake.Button( row, illegal ? "illegal" : "legal", illegal ? "Illégal" : "Légal", () => _service.AskInfo( id, rarity, !illegal ) );
			if ( item.Price < 0 ) continue;
			var price = new TextEntry();
			price.Parent = row;
			price.AddClass( "price-entry" );
			price.Numeric = true;
			price.MaxLength = 8;
			price.Text = item.Price.ToString();
			UixMake.Button( row, "price-button", "Prix", () => SendPrice( id, price.Text ) );
			price.AddEventListener( "onsubmit", () => SendPrice( id, price.Text ) );
		}
	}

	/// <summary>0 retire l'objet de la vente.</summary>
	void SendPrice( string itemId, string text )
	{
		if ( int.TryParse( text, out var price ) ) _service.AskPrice( itemId, price );
		else _adminNotice.Text = "Écris un prix entier, 0 pour ne pas vendre.";
	}

	static string AccessName( int access ) => access == UixChestSpot.Public ? "Public" : access == UixChestSpot.Jobs ? "Métiers" : "Personnel";

	void ShowAdminChests( UixAdminView view )
	{
		UixMake.Button( UixMake.Box( _rows, "uix-give" ), "", "Placer un coffre devant moi", () => _service.AskPlaceChest( "" ) );
		UixMake.Text( _rows, "muted", "Personnel : chacun n'y voit que ses affaires. Public et métiers : contenu partagé. Chaque mode garde son propre contenu." );
		foreach ( var chest in view.Chests )
		{
			var id = chest.Id;
			int access = chest.Access;
			var row = UixMake.Box( _rows, "uix-row" );
			UixMake.Text( row, "cell chest-name", $"{chest.Label}, {chest.Distance}" );
			if ( chest.Removed ) { UixMake.Button( row, "", "Remettre ici", () => _service.AskPlaceChest( id ) ); continue; }
			UixMake.Button( row, "", AccessName( access ), () => _service.AskChestAccess( id, (access + 1) % 3, "" ) );
			UixMake.Button( row, "", "Mettre ici", () => _service.AskPlaceChest( id ) );
			UixMake.Button( row, "", "Retirer", () => _service.AskRemoveChest( id ) );
			if ( access != UixChestSpot.Jobs ) continue;
			UixMake.Button( row, "", "Choisir", () => { _chestJobs = _chestJobs == id ? null : id; _adminShown = -1; } );
			if ( _chestJobs != id ) continue;
			var list = UixMake.Box( _rows, "uix-give" );
			foreach ( var job in view.Jobs )
			{
				var jobId = job.Id;
				UixMake.Button( list, chest.JobIds.Contains( jobId ) ? "chosen" : "", job.Name, () => _service.AskChestAccess( id, UixChestSpot.Jobs, jobId ) );
			}
		}
		if ( view.Chests.Count == 0 ) UixMake.Text( _rows, "muted", "Aucun coffre sur cette carte." );
	}

	void ShowAdminGround( UixAdminView view )
	{
		UixMake.Text( _rows, "muted", "Durée en minutes avant de disparaître, serveur allumé. Elle repart de zéro après un redémarrage." );
		GroundRow( false, $"Sacs à dos ({view.GroundBags} au sol)", view.Ground.BagMinutes, view.Ground.KeepBags );
		GroundRow( true, $"Objets et armes ({view.GroundItems} au sol)", view.Ground.ItemMinutes, view.Ground.KeepItems );
		UixMake.Text( _rows, "muted", "Une durée plus courte vaut aussi pour ce qui est déjà au sol. Perdu au redémarrage : effacé pour de bon, contenu compris." );
	}

	void GroundRow( bool items, string label, int minutes, bool keep )
	{
		var row = UixMake.Box( _rows, "uix-row" );
		UixMake.Text( row, "cell wide", label );
		UixMake.Button( row, keep ? "keep-button legal" : "keep-button illegal", keep ? "Gardés au redémarrage" : "Perdus au redémarrage", () => _service.AskGround( items, minutes, !keep ) );
		var entry = new TextEntry();
		entry.Parent = row;
		entry.AddClass( "price-entry" );
		entry.Numeric = true;
		entry.MaxLength = 4;
		entry.Text = minutes.ToString();
		UixMake.Button( row, "price-button", "Minutes", () => SendMinutes( items, entry.Text, keep ) );
		entry.AddEventListener( "onsubmit", () => SendMinutes( items, entry.Text, keep ) );
	}

	void SendMinutes( bool items, string text, bool keep )
	{
		if ( int.TryParse( text, out var minutes ) && UixGroundFile.IsValid( minutes ) ) _service.AskGround( items, minutes, keep );
		else _adminNotice.Text = $"Écris un nombre de minutes, de 1 à {UixGroundFile.MaxMinutes}.";
	}

	void ShowAdminSellers( UixAdminView view )
	{
		var place = UixMake.Box( _rows, "uix-give" );
		UixMake.Button( place, "", "Placer un vendeur devant moi", () => _service.AskPlaceSeller( "" ) );
		UixMake.Button( place, "", "Placer un marché noir devant moi", () => _service.AskPlaceBlackMarket() );
		int number = 0;
		foreach ( var seller in view.Sellers )
		{
			var id = seller.Id;
			var row = UixMake.Box( _rows, "uix-row" );
			UixMake.Text( row, "cell wide", $"{(seller.Black ? "Marché noir" : "Vendeur")} {++number}, {seller.Distance}" );
			UixMake.Button( row, "", "Mettre ici", () => _service.AskPlaceSeller( id ) );
			UixMake.Button( row, "", "Retirer", () => _service.AskRemoveSeller( id ) );
		}
		if ( number == 0 ) UixMake.Text( _rows, "muted", "Aucun vendeur sur cette carte." );
	}
}
