using System;
using System.Collections.Generic;
using Il2CppScheduleOne.Economy;
using Il2CppScheduleOne.ItemFramework;
using Il2CppScheduleOne.Product;
using UnityEngine;

namespace S1DealerTracker;

internal sealed class DealerInventory
{
    internal readonly Dealer Dealer;
    internal readonly string Id;
    internal Stock Stock = new();
    internal bool Ready { get; private set; }
    internal bool Dirty = true;
    internal bool Present;
    Stock scratch = new();
    readonly List<ItemSlot> slots = new();
    readonly Il2CppSystem.Action changed;
    readonly Dictionary<string, Sprite> icons = new(StringComparer.Ordinal);
    internal Sprite Icon(string product) => icons.TryGetValue(product, out var icon) ? icon : null;

    internal DealerInventory(Dealer dealer)
    {
        Dealer = dealer;
        Id = dealer.ID;
        changed = (Action)(() => Dirty = true);
    }

    // GetAllSlots() in the game concatenates NPC inventory slots with dealer overflow.
    // Bind the two source collections directly so changing their contents allocates no native list.
    internal void Bind()
    {
        var primary = Dealer.Inventory ? Dealer.Inventory.ItemSlots : null;
        var overflow = Dealer.overflowSlots;
        if (primary == null || primary.Count == 0 || overflow == null)
        {
            Unbind();
            return;
        }
        int regular = primary.Count, count = regular + overflow.Length;
        bool same = slots.Count == count;
        for (int i = 0; i < count; i++)
        {
            var slot = i < regular ? primary[i] : overflow[i - regular];
            if (slot == null) { Unbind(); return; }
            if (same && slots[i].Pointer != slot.Pointer) same = false;
        }
        if (same) return;
        Unbind();
        for (int i = 0; i < count; i++)
        {
            var slot = i < regular ? primary[i] : overflow[i - regular];
            slots.Add(slot);
            slot.onItemDataChanged += changed;
            slot.onItemInstanceChanged += changed;
        }
        Dirty = true;
    }

    internal void Unbind()
    {
        foreach (var slot in slots)
        {
            slot.onItemDataChanged -= changed;
            slot.onItemInstanceChanged -= changed;
        }
        slots.Clear();
        Dirty = true;
    }

    internal bool Read(bool synchronized)
    {
        Dirty = false;
        bool wasReady = Ready;
        Ready = false;
        if (!synchronized || slots.Count == 0) return wasReady;
        scratch.Clear();
        bool newIcon = false;
        foreach (var slot in slots)
        {
            var product = slot.ItemInstance?.TryCast<ProductItemInstance>();
            if (product == null) continue;
            var def = product.Definition;
            if (!def || string.IsNullOrEmpty(def.ID) ||
                (!string.IsNullOrEmpty(product.PackagingID) && !product.AppliedPackaging))
                return wasReady;
            scratch.Add(def.ID, slot.Quantity, product.Amount);
            if (!icons.TryGetValue(def.ID, out var icon) || !icon)
            {
                icons[def.ID] = def.Icon;
                newIcon |= !!def.Icon;
            }
        }
        scratch.Finish();
        Ready = true;
        if (Stock.SameAs(scratch)) return !wasReady || newIcon;
        (Stock, scratch) = (scratch, Stock);
        return true;
    }
}
