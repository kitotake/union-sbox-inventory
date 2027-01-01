using Sandbox;
using Sandbox.UI;

namespace UnionInventory;

public sealed class HotbarSlot : Panel
{
	public InventoryPanel Menu { get; set; }
	public SlotView Item { get; set; }
	public int Index { get; set; }
	public bool Active { get; set; }
	public bool Interactive { get; set; }
	public override bool WantsDrag => Interactive && Item != null;
	public override bool HasTooltip => Interactive && Item != null && Menu?.Dragging != true;
	protected override Panel CreateTooltipPanel() => ItemTooltip.Build( Menu, Item );

	protected override void OnParametersSet()
	{
		AddClass( "hotbar-slot" );
		SetClass( "is-active", Active );
		DeleteChildren( true );
		AddChild( new Label { Text = (Index + 1).ToString(), Classes = "hotbar-key" } );
		if ( Item == null ) return;
		if ( !string.IsNullOrEmpty( Item.IconPath ) )
		{
			var image = AddChild<Image>();
			image.Texture = Texture.Load( Item.IconPath, false );
			image.AddClass( "hotbar-image" );
		}
		else if ( !Active ) AddChild( new Label { Text = Item.Label, Classes = "hotbar-fallback" } );
		AddChild( new Label { Text = $"{Item.Quantity}x", Classes = "hotbar-quantity" } );
		if ( Active )
			AddChild( new Label { Text = Item.Label, Classes = "hotbar-name" } );
	}

	protected override void OnClick( MousePanelEvent e )
	{
		if ( !Interactive ) return;
		Menu.SelectHotbarSlot( Index );
		e.StopPropagation();
	}

	protected override void OnDragSelect( SelectionEvent e )
	{
		if ( Interactive ) Menu.BeginDrag( InventoryArea.Hands, Index );
	}

	protected override void OnDragStart( DragEvent e )
	{
		if ( !Interactive ) return;
		Menu.CancelDrag(); // oublie un drag précédent lâché dans le vide
		Menu.BeginDrag( InventoryArea.Hands, Index );
		Menu.MoveGhost( e.ScreenPosition );
	}

	protected override void OnDrag( DragEvent e )
	{
		Menu.UpdateDrag( (e.ScreenPosition.y - e.ScreenGrabPosition.y) / ScaleToScreen );
		Menu.MoveGhost( e.ScreenPosition );
	}

	protected override void OnDragEnd( DragEvent e ) => Menu.EndDrag();
	protected override void OnDragCancel( DragEvent e ) => Menu.CancelDrag();

	protected override void OnDrop( PanelEvent e )
	{
		if ( !Interactive ) return;
		Menu.DropOn( InventoryArea.Hands, Index );
		e.StopPropagation();
	}
}
