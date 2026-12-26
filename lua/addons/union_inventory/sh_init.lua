UnionFramework.Modules.Register("union_inventory", {
	version = "0.1.0",
	apiVersion = UnionFramework.API_VERSION,
	dependencies = { "union_framework" },
})

UnionFramework.Inventory = UnionFramework.Inventory or {}

UnionFramework.Modules.Initialize("union_inventory", "shared", function()
	UnionFramework.Log.Info("inventory", "shared module ready; inventory contracts are not implemented yet")
end)
