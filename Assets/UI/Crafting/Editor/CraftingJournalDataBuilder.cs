using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace LastExpedition.UI.Crafting.EditorTools
{
    // Inside the namespace so these types win over the older global inventory classes of the same name
    // (InventoryItemData, InventorySlotUI, InventoryUIController in Assets/UI/HUD Scripts).
    using LastExpedition.UI.Inventory;

    /// <summary>
    /// Creates the raw-material items, recipe assets and recipe database used by the journal.
    /// </summary>
    internal static class CraftingJournalDataBuilder
    {
        private const string MaterialFolder = "Assets/UI/Crafting/Materials";
        private const string RecipeFolder = "Assets/UI/Crafting/Recipes";
        private const string DatabasePath = "Assets/UI/Crafting/CraftingRecipeDatabase.asset";
        private const string InventoryPrefabPath = "Assets/UI/Inventory/Inventory_Canvas.prefab";
        private const string ExistingItemFolder = "Assets/UI/Inventory/Items";

        internal static CraftingRecipeDatabase Build()
        {
            EnsureFolder(MaterialFolder);
            EnsureFolder(RecipeFolder);

            var cloth = CreateMaterial("mat_cloth", "Cloth Scrap", "Icon_Mat_Cloth",
                "Torn strips of canvas and wool. The backbone of bandages, bindings and improvised repairs.",
                InventoryPocketType.MainCompartment);
            var wood = CreateMaterial("mat_wood", "Wood Stick", "Icon_Mat_Wood",
                "Dry sticks and split branches. Burns clean and carves easily.",
                InventoryPocketType.MainCompartment);
            var stone = CreateMaterial("mat_stone", "Stone", "Icon_Mat_Stone",
                "A hard, flat stone. Good for sharpening, crushing and weighting a snare.",
                InventoryPocketType.TopFlap);
            var herb = CreateMaterial("mat_herb", "Herb", "Icon_Mat_Herb",
                "Bitter field herbs with a sharp green scent. Crushed, they clean and close a wound.",
                InventoryPocketType.TopFlap);
            var metal = CreateMaterial("mat_metal", "Metal Scrap", "Icon_Mat_Metal",
                "Bent plates and salvaged fittings. Rusty, but still worth more than gold out here.",
                InventoryPocketType.LeftSidePouch);
            var cordage = CreateMaterial("mat_cordage", "Cordage", "Icon_Mat_Cordage",
                "Twisted plant fibre and old bootlace. Binds, lifts and holds when nothing else will.",
                InventoryPocketType.RightSidePouch);
            var resin = CreateMaterial("mat_resin", "Resin", "Icon_Mat_Resin",
                "Sticky pine resin gathered from split bark. A waterproof glue and a fire starter.",
                InventoryPocketType.TopFlap);

            var bandage = LoadExisting("Item_Bandage");
            var rope = LoadExisting("Item_ClimbingRope");
            var ductTape = LoadExisting("Item_DuctTape");
            var flashlight = LoadExisting("Item_Flashlight");
            var matches = LoadExisting("Item_Matches");
            var medkit = LoadExisting("Item_Medkit");
            var knife = LoadExisting("Item_SurvivalKnife");
            var canteen = LoadExisting("Item_WaterCanteen");

            var recipes = new List<CraftingRecipeData>
            {
                CreateRecipe("recipe_bandage", bandage, 1,
                    "Strips of clean cloth pressed with crushed herbs. Stops bleeding and keeps a wound closed on the trail.",
                    new List<CraftingIngredient>
                    {
                        new CraftingIngredient(cloth, 2),
                        new CraftingIngredient(herb, 1),
                    }),
                CreateRecipe("recipe_medkit", medkit, 1,
                    "A proper field kit. Bandages, salves and a needle, packed tight against the wet and the cold.",
                    new List<CraftingIngredient>
                    {
                        new CraftingIngredient(cloth, 3),
                        new CraftingIngredient(herb, 2),
                        new CraftingIngredient(resin, 1),
                    }),
                CreateRecipe("recipe_knife", knife, 1,
                    "A sturdy blade ground from scrap steel. Splits kindling, skins game and cuts cord in one stroke.",
                    new List<CraftingIngredient>
                    {
                        new CraftingIngredient(metal, 3),
                        new CraftingIngredient(wood, 1),
                        new CraftingIngredient(cordage, 1),
                    }),
                CreateRecipe("recipe_climbing_rope", rope, 1,
                    "Twisted cordage, waxed against rot. Long enough for a short rappel and strong enough to trust.",
                    new List<CraftingIngredient>
                    {
                        new CraftingIngredient(cordage, 3),
                        new CraftingIngredient(resin, 1),
                    }),
                CreateRecipe("recipe_canteen", canteen, 1,
                    "A sealed metal flask wrapped in cord. Every drop carried is a day bought on the road.",
                    new List<CraftingIngredient>
                    {
                        new CraftingIngredient(metal, 4),
                        new CraftingIngredient(resin, 1),
                    }),
                CreateRecipe("recipe_flashlight", flashlight, 1,
                    "A hand lamp built around a salvaged cell. The dark is the first thing an expedition must beat.",
                    new List<CraftingIngredient>
                    {
                        new CraftingIngredient(metal, 2),
                        new CraftingIngredient(cordage, 1),
                        new CraftingIngredient(resin, 1),
                    }),
                CreateRecipe("recipe_matches", matches, 2,
                    "Waxed matches that strike true, even damp. Fire means warmth, clean water and a signal.",
                    new List<CraftingIngredient>
                    {
                        new CraftingIngredient(wood, 2),
                        new CraftingIngredient(cloth, 1),
                        new CraftingIngredient(resin, 1),
                    }),
                CreateRecipe("recipe_duct_tape", ductTape, 1,
                    "Torn cloth soaked in resin. Sticks to almost anything and mends everything else.",
                    new List<CraftingIngredient>
                    {
                        new CraftingIngredient(cloth, 2),
                        new CraftingIngredient(resin, 1),
                    }),
            };

            var database = AssetDatabase.LoadAssetAtPath<CraftingRecipeDatabase>(DatabasePath);
            if (database == null)
            {
                database = ScriptableObject.CreateInstance<CraftingRecipeDatabase>();
                AssetDatabase.CreateAsset(database, DatabasePath);
            }

            var so = new SerializedObject(database);
            var listProperty = so.FindProperty("recipes");
            listProperty.arraySize = recipes.Count;
            for (int i = 0; i < recipes.Count; i++)
            {
                listProperty.GetArrayElementAtIndex(i).objectReferenceValue = recipes[i];
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(database);

            AddStarterMaterials(new Dictionary<InventoryItemData, int>
            {
                { cloth, 6 },
                { wood, 5 },
                { stone, 4 },
                { herb, 5 },
                { metal, 4 },
                { cordage, 4 },
                { resin, 3 },
            });

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return database;
        }

        private static InventoryItemData CreateMaterial(string id, string name, string iconName, string description, InventoryPocketType pocket)
        {
            string path = $"{MaterialFolder}/{name.Replace(" ", "")}.asset";
            var asset = AssetDatabase.LoadAssetAtPath<InventoryItemData>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<InventoryItemData>();
                AssetDatabase.CreateAsset(asset, path);
            }

            var icon = CraftingJournalIconArt.Load(iconName);
            var so = new SerializedObject(asset);
            so.FindProperty("itemId").stringValue = id;
            so.FindProperty("itemName").stringValue = name;
            so.FindProperty("itemIcon").objectReferenceValue = icon;
            so.FindProperty("description").stringValue = description;
            so.FindProperty("defaultPocket").enumValueIndex = (int)pocket;
            so.FindProperty("isStackable").boolValue = true;
            so.FindProperty("maxStackSize").intValue = 99;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
            return asset;
        }

        private static InventoryItemData LoadExisting(string assetName)
        {
            var asset = AssetDatabase.LoadAssetAtPath<InventoryItemData>($"{ExistingItemFolder}/{assetName}.asset");
            if (asset == null)
            {
                Debug.LogWarning($"[CraftingJournal] Could not find inventory item asset {ExistingItemFolder}/{assetName}.asset");
            }
            return asset;
        }

        private static CraftingRecipeData CreateRecipe(string assetName, InventoryItemData result, int amount,
            string description, List<CraftingIngredient> ingredients)
        {
            string path = $"{RecipeFolder}/{assetName}.asset";
            var recipe = AssetDatabase.LoadAssetAtPath<CraftingRecipeData>(path);
            if (recipe == null)
            {
                recipe = ScriptableObject.CreateInstance<CraftingRecipeData>();
                AssetDatabase.CreateAsset(recipe, path);
            }

            recipe.Configure(assetName, result, amount, description, null, ingredients);
            EditorUtility.SetDirty(recipe);
            return recipe;
        }

        private static void AddStarterMaterials(Dictionary<InventoryItemData, int> materials)
        {
            if (!System.IO.File.Exists(InventoryPrefabPath))
            {
                Debug.LogWarning("[CraftingJournal] Inventory prefab not found; starter materials were not added.");
                return;
            }

            var contents = PrefabUtility.LoadPrefabContents(InventoryPrefabPath);
            try
            {
                var manager = contents.GetComponentInChildren<InventoryManager>(true);
                if (manager == null)
                {
                    Debug.LogWarning("[CraftingJournal] InventoryManager not found in inventory prefab.");
                    return;
                }

                var so = new SerializedObject(manager);
                var starterItems = so.FindProperty("starterItems");
                if (starterItems == null || !starterItems.isArray)
                {
                    Debug.LogWarning("[CraftingJournal] starterItems list not found on InventoryManager.");
                    return;
                }

                foreach (var pair in materials)
                {
                    if (pair.Key == null) continue;

                    bool alreadyPresent = false;
                    for (int i = 0; i < starterItems.arraySize; i++)
                    {
                        var itemProperty = starterItems.GetArrayElementAtIndex(i).FindPropertyRelative("item");
                        if (itemProperty != null && itemProperty.objectReferenceValue == pair.Key)
                        {
                            alreadyPresent = true;
                            break;
                        }
                    }
                    if (alreadyPresent) continue;

                    starterItems.InsertArrayElementAtIndex(starterItems.arraySize);
                    var entry = starterItems.GetArrayElementAtIndex(starterItems.arraySize - 1);
                    entry.FindPropertyRelative("item").objectReferenceValue = pair.Key;
                    entry.FindPropertyRelative("quantity").intValue = pair.Value;
                    entry.FindPropertyRelative("pocket").enumValueIndex = (int)pair.Key.DefaultPocket;
                }

                so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(contents, InventoryPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            var parent = System.IO.Path.GetDirectoryName(folder)?.Replace('\\', '/');
            var leaf = System.IO.Path.GetFileName(folder);
            if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
