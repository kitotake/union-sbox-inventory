using Sandbox;
using Sandbox.UI;

namespace UnionInventory;

public sealed class ItemSlot : Panel
{
	public InventoryPanel Menu { get; set; }
	public SlotView Item { get; set; }
	public InventoryArea Area { get; set; }
	public int Index { get; set; }
	public bool IsSelected { get; set; }
	public bool IsActiveHand { get; set; }

	public override bool WantsDrag => Item != null;
	public override bool HasTooltip => Item != null && Menu?.Dragging != true;
	protected override Panel CreateTooltipPanel() => ItemTooltip.Build( Menu, Item );

	protected override void OnParametersSet()
	{
		AddClass( "slot" );
		SetClass( "selected", IsSelected );
		SetClass( "hand", Area == InventoryArea.Hands );
		SetClass( "active-hand", IsActiveHand );
		SetClass( "empty", Item == null );
		DeleteChildren( true );
		if ( Area == InventoryArea.Hands )
			AddChild( new Label { Text = (Index + 1).ToString(), Classes = "slot-key" } );
		if ( Item == null ) return;
		if ( !string.IsNullOrEmpty( Item.IconPath ) )
		{
			var image = AddChild<Image>();
			image.Texture = Texture.Load( Item.IconPath, false );
			image.AddClass( "item-image" );
			AddChild( new Label { Text = Item.Label, Classes = "slot-name" } );
		}
		else AddChild( new Label { Text = Item.Label, Classes = "item-fallback" } );
		AddChild( new Label { Text = $"{Item.Quantity}x", Classes = "slot-quantity" } );
	}

	protected override void OnClick( MousePanelEvent e )
	{
		Menu.SelectSlot( Area, Index );
		e.StopPropagation();
	}

	protected override void OnDoubleClick( MousePanelEvent e )
	{
		Menu.UseSlot( Area, Index );
		e.StopPropagation();
	}

	protected override void OnDragSelect( SelectionEvent e ) => Menu.BeginDrag( Area, Index );
	protected override void OnDragStart( DragEvent e )
	{
		Menu.CancelDrag(); // oublie un drag précédent lâché dans le vide
		Menu.BeginDrag( Area, Index );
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
		Menu.DropOn( Area, Index );
		e.StopPropagation();
	}
}
