using System;
using Sandbox;

namespace UnionInventory;

public sealed partial class InventoryComponent
{
	[Property] public SkinnedModelRenderer CharacterBody { get; set; }
	[Property] public Model BackpackModel { get; set; }
	[Property] public bool BackpackUsesBoneMerge { get; set; } = true;
	[Property] public string BackpackBone { get; set; } = "spine_2";
	[Property] public Vector3 BackpackOffset { get; set; }
	[Property] public Angles BackpackAngles { get; set; }

	[Sync( SyncFlags.FromHost )] public bool BackpackVisible { get; private set; }
	public int SelectedHand { get; private set; }
	/// <summary>Objet de la main active, disponible côté hôte.</summary>
	public ItemType SelectedHandType => Hands.Slots[SelectedHand]?.Type;
	public float LastHandSelectionTime { get; private set; } = -1000f;
	public event Action<InventoryComponent, int> HandSelected;
	GameObject _backpackVisual;
	SkinnedModelRenderer _body;
	bool _awaitingHandSelection;

	protected override void OnUpdate()
	{
		UpdateBackpackVisual();
		if ( IsProxy ) return;
		if ( !string.IsNullOrEmpty( HotbarModifier ) && !Input.Keyboard.Down( HotbarModifier ) ) return;
		for ( int i = 0; i < HandCount; i++ )
		{
			if ( Input.Keyboard.Pressed( (i + 1).ToString() ) )
			{
				SelectHand( i );
				break;
			}
		}
	}

	public void SelectHand( int index )
	{
		if ( index < 0 || index >= HandCount || IsProxy ) return;
		SelectedHand = index;
		_awaitingHandSelection = true;
		LastHandSelectionTime = RealTime.Now;
		Version++;
		if ( !Networking.IsActive && Networking.IsHost ) ApplyHandSelection( index );
		else RequestSelectHand( index );
	}

	[Rpc.Host]
	public void RequestSelectHand( int index )
	{
		if ( Allowed() ) ApplyHandSelection( index );
	}

	void ApplyHandSelection( int index )
	{
		if ( index < 0 || index >= HandCount || !IsReady ) return;
		SelectedHand = index;
		_awaitingHandSelection = false;
		HandSelected?.Invoke( this, index );
		SaveCharacterChange();
		Push();
	}

	void NotifyHandIfChanged( int previousRevision )
	{
		if ( Hands.Revision( SelectedHand ) != previousRevision )
			HandSelected?.Invoke( this, SelectedHand );
	}

	void ApplyHandView( int index )
	{
		if ( index < 0 || index >= HandCount ) return;
		if ( _awaitingHandSelection && SelectedHand != index && RealTime.Now - LastHandSelectionTime < 2f ) return;
		SelectedHand = index;
		_awaitingHandSelection = false;
	}

	void ClearBackpackVisual()
	{
		if ( _backpackVisual.IsValid() ) _backpackVisual.Destroy();
		_backpackVisual = null;
		_body = null;
	}

	void UpdateBackpackVisual()
	{
		if ( !BackpackVisible )
		{
			if ( _backpackVisual.IsValid() ) ClearBackpackVisual();
			return;
		}
		if ( _backpackVisual.IsValid() && (!_body.IsValid() || (CharacterBody.IsValid() && _body != CharacterBody)) )
			ClearBackpackVisual();
		if ( _backpackVisual.IsValid() ) return;
		_body = CharacterBody.IsValid() ? CharacterBody : Components.GetInDescendantsOrSelf<SkinnedModelRenderer>();
		if ( !_body.IsValid() ) return;
		var model = BackpackModel ?? Model.Load( "models/clothing/community/tactical_backpack/tactical_backpack_male.vmdl" );
		if ( model == null ) return;
		GameObject parent = _body.GameObject;
		if ( !BackpackUsesBoneMerge )
		{
			_body.CreateBoneObjects = true;
			parent = _body.GetBoneObject( BackpackBone );
			if ( !parent.IsValid() ) return;
		}
		_backpackVisual = new GameObject( parent, true, "Backpack" );
		_backpackVisual.LocalPosition = BackpackOffset;
		_backpackVisual.LocalRotation = Rotation.From( BackpackAngles );
		if ( BackpackUsesBoneMerge )
		{
			var renderer = _backpackVisual.Components.Create<SkinnedModelRenderer>();
			renderer.Model = model;
			renderer.BoneMergeTarget = _body;
		}
		else _backpackVisual.Components.Create<ModelRenderer>().Model = model;
	}

	protected override void OnDisabled() => ClearBackpackVisual();
	protected override void OnDestroy() => ClearBackpackVisual();
}
