-- Functional test of the server API. Outside the game: `lua tests/inventory_test.lua` (framework stubbed).
-- With the real module already loaded, the same calls run against it.
local standalone = UnionFramework == nil
if standalone then
	UnionFramework = {
		Inventory = {},
		Log = { Info = function() end },
		Services = { Register = function() end },
		Modules = { Initialize = function(_, _, callback) callback() end },
	}
	dofile("lua/addons/union_inventory/sv_init.lua")
end

local I = UnionFramework.Inventory
local passed, failed = 0, 0
local function check(name, condition)
	if condition then passed = passed + 1 else failed = failed + 1; print("FAIL: " .. name) end
end
local function refused(name, code, ok, err)
	check(name, not ok and err == code)
end

local water, bread, owner = "test_water", "test_bread", "test_owner"
I.RegisterItem({ id = water, label = "Water", maxStack = 10 })
I.RegisterItem({ id = bread, label = "Bread", maxStack = 5 })
I.Delete(owner)

local function count(itemId)
	local snapshot, total = I.GetSnapshot(owner), 0
	for index = 1, snapshot.slotCount do
		local stack = snapshot.slots[index]
		if stack and stack.itemId == itemId then total = total + stack.quantity end
	end
	return total
end

refused("duplicate item", "item_already_registered", I.RegisterItem({ id = water, label = "W", maxStack = 1 }))
refused("bad definition", "invalid_definition", I.RegisterItem({ id = "x", label = "X", maxStack = 0 }))
refused("nil owner", "invalid_owner", I.Create(nil, 3))
refused("zero slots", "invalid_slot_count", I.Create(owner, 0))
check("create", I.Create(owner, 3))

for _, quantity in ipairs({ 0, -1, 1.5, 0 / 0, math.huge, "2" }) do
	refused("bad quantity " .. tostring(quantity), "invalid_quantity", I.AddItem(owner, water, quantity))
end
refused("unknown item", "unknown_item", I.AddItem(owner, "nope", 1))
refused("unknown inventory", "unknown_inventory", I.AddItem("nobody", water, 1))

check("add", I.AddItem(owner, water, 12) and count(water) == 12)
refused("overflow", "not_enough_space", I.AddItem(owner, water, 19))
check("overflow changes nothing", count(water) == 12)
refused("remove too many", "not_enough_items", I.RemoveItem(owner, water, 13))
refused("bad slot", "invalid_slot", I.MoveItem(owner, 1, 4))
refused("empty source", "empty_slot", I.MoveItem(owner, 3, 1))
check("move", I.MoveItem(owner, 2, 3) and I.GetSnapshot(owner).slots[3].quantity == 2)
refused("merge into full stack", "stack_full", I.MoveItem(owner, 3, 1))
check("swap", I.AddItem(owner, bread, 1) and I.MoveItem(owner, 2, 1) and I.GetSnapshot(owner).slots[1].itemId == bread)
check("remove", I.RemoveItem(owner, water, 11) and count(water) == 1)

local copy = I.GetSnapshot(owner)
copy.slots[2].quantity = 99
check("snapshot is a copy", count(water) == 1)

-- Reconnection: server code calls Create again for the same owner.
refused("create again", "inventory_already_exists", I.Create(owner, 3))
check("content kept", count(water) == 1 and count(bread) == 1)

-- Random operations must never break stack limits or totals.
math.randomseed(42)
local expected = { [water] = count(water), [bread] = count(bread) }
local consistent = true
for _ = 1, 5000 do
	local item = math.random(2) == 1 and water or bread
	local quantity, action = math.random(12), math.random(3)
	if action == 1 then
		if I.AddItem(owner, item, quantity) then expected[item] = expected[item] + quantity end
	elseif action == 2 then
		if I.RemoveItem(owner, item, quantity) then expected[item] = expected[item] - quantity end
	else
		I.MoveItem(owner, math.random(3), math.random(3))
	end
	for _, stack in pairs(I.GetSnapshot(owner).slots) do
		consistent = consistent and stack.quantity >= 1 and stack.quantity <= stack.maxStack
	end
	consistent = consistent and count(water) == expected[water] and count(bread) == expected[bread]
end
check("5000 random operations", consistent)

check("delete", I.Delete(owner))
refused("deleted", "unknown_inventory", I.GetSnapshot(owner))

print(string.format("%d passed, %d failed", passed, failed))
if standalone and failed > 0 then os.exit(1) end
