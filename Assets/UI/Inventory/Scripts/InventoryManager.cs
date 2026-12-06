using System;
using System.Collections.Generic;
using UnityEngine;

namespace LastExpedition.UI.Inventory
{
    /// <summary>
    /// Manages the 5-pocket survival backpack inventory (4 slots per pocket).
    /// Call AddItem(...) when the player finds items in the world.
    /// </summary>
    public class InventoryManager : MonoBehaviour
    {
        public const int SlotsPerPocket = 4;
        public const int PocketCount = 5;

        public static InventoryManager Instance { get; private set; }

        [Serializable]
        public struct StarterItemEntry
        {
            public InventoryItemData item;
            public int quantity;
            public InventoryPocketType pocket;
        }

        [Header("Starter / Found Items")]
        [SerializeField] private List<StarterItemEntry> starterItems = new List<StarterItemEntry>();

        private readonly Dictionary<InventoryPocketType, InventorySlotData[]> _pockets =
            new Dictionary<InventoryPocketType, InventorySlotData[]>();

        public event Action OnInventoryChanged;

        // Pocket names set at runtime (e.g. by BackpackInventoryBridge: "HAND SLOTS", "NOTES"...).
        private static readonly Dictionary<InventoryPocketType, string> PocketNameOverrides =
            new Dictionary<InventoryPocketType, string>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            PocketNameOverrides.Clear();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            InitializePockets();
            PopulateStarterItems();
        }

        private void InitializePockets()
        {
            foreach (InventoryPocketType pocket in Enum.GetValues(typeof(InventoryPocketType)))
            {
                var slots = new InventorySlotData[SlotsPerPocket];
                for (int i = 0; i < SlotsPerPocket; i++)
                {
                    slots[i] = new InventorySlotData();
                }
                _pockets[pocket] = slots;
            }
        }

        private void PopulateStarterItems()
        {
            foreach (var entry in starterItems)
            {
                if (entry.item != null && entry.quantity > 0)
                {
                    AddItemToPocket(entry.pocket, entry.item, entry.quantity, notify: false);
                }
            }
            OnInventoryChanged?.Invoke();
        }

        /// <summary>
        /// Replaces everything in every pocket at once and notifies the UI a single time.
        /// For another inventory feeding this UI (the player's own inventory, see BackpackInventoryBridge).
        /// Each pocket gets at least <paramref name="minSlotsPerPocket"/> slots, more if it holds more items.
        /// </summary>
        public void SetAllPockets(IDictionary<InventoryPocketType, List<InventorySlotData>> contents, int minSlotsPerPocket = SlotsPerPocket)
        {
            foreach (InventoryPocketType pocket in Enum.GetValues(typeof(InventoryPocketType)))
            {
                List<InventorySlotData> items = null;
                if (contents != null) contents.TryGetValue(pocket, out items);
                int count = Mathf.Max(minSlotsPerPocket, items != null ? items.Count : 0);
                var slots = new InventorySlotData[count];
                for (int i = 0; i < count; i++)
                {
                    slots[i] = items != null && i < items.Count && items[i] != null ? items[i] : new InventorySlotData();
                }
                _pockets[pocket] = slots;
            }
            OnInventoryChanged?.Invoke();
        }

        /// <summary>Shows a different name for a pocket (null or empty = the default name).</summary>
        public static void SetPocketDisplayName(InventoryPocketType pocket, string displayName)
        {
            if (string.IsNullOrEmpty(displayName)) PocketNameOverrides.Remove(pocket);
            else PocketNameOverrides[pocket] = displayName;
        }

        private static readonly Dictionary<InventoryPocketType, int> PocketColumnOverrides = new Dictionary<InventoryPocketType, int>();

        /// <summary>How many slots per row this pocket's grid shows (0 = automatic).</summary>
        public static void SetPocketColumns(InventoryPocketType pocket, int columns)
        {
            if (columns <= 0) PocketColumnOverrides.Remove(pocket);
            else PocketColumnOverrides[pocket] = columns;
        }

        public static int GetPocketColumns(InventoryPocketType pocket) =>
            PocketColumnOverrides.TryGetValue(pocket, out int c) ? c : 0;

        public InventorySlotData[] GetPocketSlots(InventoryPocketType pocket)
        {
            return _pockets.TryGetValue(pocket, out var slots) ? slots : Array.Empty<InventorySlotData>();
        }

        public int GetPocketUsedSlots(InventoryPocketType pocket)
        {
            if (!_pockets.TryGetValue(pocket, out var slots)) return 0;
            int count = 0;
            for (int i = 0; i < slots.Length; i++)
            {
                if (!slots[i].IsEmpty) count++;
            }
            return count;
        }

        /// <summary>
        /// Total quantity of an item across every pocket. Used by crafting to check requirements.
        /// </summary>
        public int GetItemCount(InventoryItemData item)
        {
            if (item == null) return 0;

            int count = 0;
            foreach (var slots in _pockets.Values)
            {
                for (int i = 0; i < slots.Length; i++)
                {
                    if (slots[i].item == item)
                    {
                        count += slots[i].quantity;
                    }
                }
            }
            return count;
        }

        /// <summary>
        /// How many more of this item the backpack can hold across every pocket.
        /// Used to reject a craft before any material is consumed.
        /// </summary>
        public int GetItemCapacity(InventoryItemData item)
        {
            if (item == null) return 0;

            int space = 0;
            foreach (var slots in _pockets.Values)
            {
                for (int i = 0; i < slots.Length; i++)
                {
                    if (slots[i].IsEmpty)
                    {
                        space += item.IsStackable ? item.MaxStackSize : 1;
                    }
                    else if (item.IsStackable && slots[i].item == item)
                    {
                        space += Mathf.Max(0, item.MaxStackSize - slots[i].quantity);
                    }
                }
            }
            return space;
        }

        public bool CanAddItem(InventoryItemData item, int amount = 1)
        {
            return item != null && amount > 0 && GetItemCapacity(item) >= amount;
        }

        /// <summary>
        /// Adds a found item into its default pocket first, or any available pocket if full.
        /// Returns true if the full quantity (or at least part of it) was stored.
        /// </summary>
        public bool AddItem(InventoryItemData item, int amount = 1)
        {
            if (item == null || amount <= 0) return false;

            int remaining = amount;
            remaining = TryAddToPocketInternal(item.DefaultPocket, item, remaining);

            if (remaining > 0)
            {
                foreach (InventoryPocketType pocket in Enum.GetValues(typeof(InventoryPocketType)))
                {
                    if (pocket == item.DefaultPocket) continue;
                    remaining = TryAddToPocketInternal(pocket, item, remaining);
                    if (remaining <= 0) break;
                }
            }

            bool addedAny = remaining < amount;
            if (addedAny)
            {
                OnInventoryChanged?.Invoke();
            }
            return remaining == 0;
        }

        /// <summary>
        /// Adds an item directly into a specific pocket.
        /// </summary>
        public bool AddItemToPocket(InventoryPocketType pocket, InventoryItemData item, int amount = 1, bool notify = true)
        {
            if (item == null || amount <= 0) return false;
            int remaining = TryAddToPocketInternal(pocket, item, amount);
            if (notify && remaining < amount)
            {
                OnInventoryChanged?.Invoke();
            }
            return remaining == 0;
        }

        /// <summary>
        /// Removes up to the requested amount of an item across all pockets.
        /// </summary>
        public bool RemoveItem(InventoryItemData item, int amount = 1)
        {
            if (item == null || amount <= 0) return false;

            int remaining = amount;
            foreach (InventoryPocketType pocket in Enum.GetValues(typeof(InventoryPocketType)))
            {
                var slots = _pockets[pocket];
                for (int i = 0; i < slots.Length && remaining > 0; i++)
                {
                    if (slots[i].item == item && slots[i].quantity > 0)
                    {
                        int take = Mathf.Min(slots[i].quantity, remaining);
                        slots[i].quantity -= take;
                        remaining -= take;
                        if (slots[i].quantity <= 0)
                        {
                            slots[i].Clear();
                        }
                    }
                }
            }

            if (remaining < amount)
            {
                OnInventoryChanged?.Invoke();
            }
            return remaining == 0;
        }

        private int TryAddToPocketInternal(InventoryPocketType pocket, InventoryItemData item, int amount)
        {
            if (!_pockets.TryGetValue(pocket, out var slots)) return amount;
            int remaining = amount;

            // 1. Stack onto existing slots if stackable
            if (item.IsStackable)
            {
                for (int i = 0; i < slots.Length && remaining > 0; i++)
                {
                    if (slots[i].item == item && slots[i].quantity < item.MaxStackSize)
                    {
                        int space = item.MaxStackSize - slots[i].quantity;
                        int add = Mathf.Min(space, remaining);
                        slots[i].quantity += add;
                        remaining -= add;
                    }
                }
            }

            // 2. Fill empty slots
            for (int i = 0; i < slots.Length && remaining > 0; i++)
            {
                if (slots[i].IsEmpty)
                {
                    int add = item.IsStackable ? Mathf.Min(item.MaxStackSize, remaining) : 1;
                    slots[i].item = item;
                    slots[i].quantity = add;
                    remaining -= add;
                }
            }

            return remaining;
        }

        public static string GetPocketDisplayName(InventoryPocketType pocket)
        {
            if (PocketNameOverrides.TryGetValue(pocket, out string custom)) return custom;
            switch (pocket)
            {
                case InventoryPocketType.TopFlap: return "TOP FLAP";
                case InventoryPocketType.MainCompartment: return "MAIN COMPARTMENT";
                case InventoryPocketType.LeftSidePouch: return "LEFT SIDE POUCH";
                case InventoryPocketType.RightSidePouch: return "RIGHT SIDE POUCH";
                case InventoryPocketType.FrontPocket: return "FRONT POCKET";
                default: return pocket.ToString().ToUpperInvariant();
            }
        }
    }
}
