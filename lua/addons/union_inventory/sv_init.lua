-- Server-authoritative, in-memory inventory. State is private and lost on reload.
local Inventory = UnionFramework.Inventory

local MAX_SLOTS = 200
local MAX_QUANTITY = 1000000

local definitions = {}
local inventories = {}

local function isCount(value, max)
	return type(value) == "number" and value >= 1 and value <= max and value == math.floor(value)
end

local function isId(value)
	return type(value) == "string" and value ~= "" and #value <= 64
end

function Inventory.RegisterItem(definition)
	if type(definition) ~= "table" or not isId(definition.id) then return false, "invalid_definition" end
	if type(definition.label) ~= "string" or definition.label == "" then return false, "invalid_definition" end
	if not isCount(definition.maxStack, MAX_QUANTITY) then return false, "invalid_definition" end
	if definitions[definition.id] then return false, "item_already_registered" end

	definitions[definition.id] = { id = definition.id, label = definition.label, maxStack = definition.maxStack }
	return true
end

function Inventory.Create(ownerId, slotCount)
	if not isId(ownerId) then return false, "invalid_owner" end
	if not isCount(slotCount, MAX_SLOTS) then return false, "invalid_slot_count" end
	if inventories[ownerId] then return false, "inventory_already_exists" end

	inventories[ownerId] = { slotCount = slotCount, slots = {} }
	return true
end

function Inventory.Delete(ownerId)
	if not inventories[ownerId] then return false, "unknown_inventory" end
	inventories[ownerId] = nil
	return true
end

local function resolve(ownerId, itemId, quantity)
	local inventory = inventories[ownerId]
	if not inventory then return nil, "unknown_inventory" end
	local definition = definitions[itemId]
	if not definition then return nil, "unknown_item" end
	if not isCount(quantity, MAX_QUANTITY) then return nil, "invalid_quantity" end
	return inventory, definition
end

-- All or nothing: the whole quantity fits, or nothing changes.
function Inventory.AddItem(ownerId, itemId, quantity)
	local inventory, definition = resolve(ownerId, itemId, quantity)
	if not inventory then return false, definition end

	local free = 0
	for index = 1, inventory.slotCount do
		local stack = inventory.slots[index]
		if not stack then
			free = free + definition.maxStack
		elseif stack.itemId == itemId then
			free = free + definition.maxStack - stack.quantity
		end
	end
	if free < quantity then return false, "not_enough_space" end

	-- First pass fills existing stacks, second pass uses empty slots.
	for pass = 1, 2 do
		for index = 1, inventory.slotCount do
			if quantity == 0 then return true end
			local stack = inventory.slots[index]
			if pass == 1 and stack and stack.itemId == itemId then
				local moved = math.min(quantity, definition.maxStack - stack.quantity)
				stack.quantity = stack.quantity + moved
				quantity = quantity - moved
			elseif pass == 2 and not stack then
				local moved = math.min(quantity, definition.maxStack)
				inventory.slots[index] = { itemId = itemId, quantity = moved }
				quantity = quantity - moved
			end
		end
	end
	return true
end

-- All or nothing. Without a slot, the last slots are emptied first.
function Inventory.RemoveItem(ownerId, itemId, quantity, slot)
	local inventory, definition = resolve(ownerId, itemId, quantity)
	if not inventory then return false, definition end
	if slot ~= nil and not isCount(slot, inventory.slotCount) then return false, "invalid_slot" end

	local first, last = slot or 1, slot or inventory.slotCount
	local available = 0
	for index = first, last do
		local stack = inventory.slots[index]
		if stack and stack.itemId == itemId then available = available + stack.quantity end
	end
	if available < quantity then return false, "not_enough_items" end

	for index = last, first, -1 do
		local stack = inventory.slots[index]
		if quantity > 0 and stack and stack.itemId == itemId then
			local taken = math.min(quantity, stack.quantity)
			stack.quantity = stack.quantity - taken
			quantity = quantity - taken
			if stack.quantity == 0 then inventory.slots[index] = nil end
		end
	end
	return true
end

-- Empty target: move. Same item: merge up to maxStack. Other item: swap.
function Inventory.MoveItem(ownerId, fromSlot, toSlot)
	local inventory = inventories[ownerId]
	if not inventory then return false, "unknown_inventory" end
	if not isCount(fromSlot, inventory.slotCount) or not isCount(toSlot, inventory.slotCount) then
		return false, "invalid_slot"
	end

	local source, target = inventory.slots[fromSlot], inventory.slots[toSlot]
	if not source then return false, "empty_slot" end
	if fromSlot == toSlot then return true end

	if target and target.itemId == source.itemId then
		local moved = math.min(source.quantity, definitions[source.itemId].maxStack - target.quantity)
		if moved == 0 then return false, "stack_full" end
		target.quantity = target.quantity + moved
		source.quantity = source.quantity - moved
		if source.quantity == 0 then inventory.slots[fromSlot] = nil end
	else
		inventory.slots[fromSlot], inventory.slots[toSlot] = target, source
	end
	return true
end

-- Returns a fresh copy; editing it has no effect on the inventory.
function Inventory.GetSnapshot(ownerId)
	local inventory = inventories[ownerId]
	if not inventory then return nil, "unknown_inventory" end

	local snapshot = { slotCount = inventory.slotCount, slots = {} }
	for index, stack in pairs(inventory.slots) do
		snapshot.slots[index] = {
			itemId = stack.itemId,
			label = definitions[stack.itemId].label,
			maxStack = definitions[stack.itemId].maxStack,
			quantity = stack.quantity,
		}
	end
	return snapshot
end

UnionFramework.Modules.Initialize("union_inventory", "server", function()
	UnionFramework.Services.Register("union_inventory", "inventory", Inventory)
	UnionFramework.Log.Info("inventory", "server inventory API ready (in memory, not persisted)")
end)
