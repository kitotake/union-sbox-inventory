using Sandbox;
using Sandbox.UI;

namespace UnionInventory;

/// <summary>Icône de l'objet qui suit la souris pendant un glisser-déposer.</summary>
public sealed class DragGhost : Panel
{
	public DragGhost( SlotView item )
	{
		AddClass( "drag-ghost" );
		if ( !string.IsNullOrEmpty( item.IconPath ) )
		{
			var image = AddChild<Image>();
			image.Texture = Texture.Load( item.IconPath, false );
			image.AddClass( "ghost-image" );
		}
		else AddChild( new Label { Text = item.Label, Classes = "ghost-name" } );
		if ( item.Quantity > 1 ) AddChild( new Label { Text = $"{item.Quantity}x", Classes = "ghost-quantity" } );
	}

	public void MoveTo( Vector2 screen )
	{
		Style.Left = Length.Pixels( screen.x * ScaleFromScreen );
		Style.Top = Length.Pixels( screen.y * ScaleFromScreen );
	}
}
