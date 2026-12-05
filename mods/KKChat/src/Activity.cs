using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Il2CppFishNet.Connection;
using Il2CppScheduleOne.Economy;
using Il2CppScheduleOne.Money;
using Il2CppScheduleOne.NPCs;
using Il2CppScheduleOne.Product;
using Il2CppScheduleOne.UI.Shop;

namespace KKChat;

internal static class Activity
{
    internal static Authority Host => Network.Loaded && Mod.Net.Ready ? Mod.Net.Host : null;
    static float? Worth()
    {
        if (Host == null || !MoneyManager.InstanceExists) return null;
        var money = MoneyManager.Instance;
        if (money.onNetworthCalculation == null) return null;
        float value = money.GetNetWorth();
        return float.IsFinite(value) ? value : null;
    }
    static Currency Cash(float value) => new(MoneyManager.FormatAmount(value, value != MathF.Truncate(value), false));
    static bool Significant(float amount, float? worth) => Rules.Significant(amount, worth, Settings.Minimum, Settings.Fraction);
    static string Place(string name) => Rules.Clean(name, 100) ?? "the shop";
    static bool IsSupplierShop(ShopInterface shop)
    {
        // Called only during an actual checkout. Suppliers own the meetup's ShopInterface.
        var npcs = NPCManager.NPCRegistry;
        for (int i = 0; npcs != null && i < npcs.Count; i++)
        {
            var supplier = npcs[i]?.TryCast<Supplier>();
            if (supplier && supplier.Shop == shop) return true;
        }
        return false;
    }
    static Person requestActor;

    // Reader -> logic is a synchronous FishNet dispatch. Save the outer scope for nested calls.
    [HarmonyPatch]
    static class RequestSender
    {
        static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(Customer), nameof(Customer.RpcReader___Server_ProcessHandoverServerSide_3315874220));
            yield return AccessTools.Method(typeof(Supplier), nameof(Supplier.RpcReader___Server_ChangeDebt_431000436));
            yield return AccessTools.Method(typeof(MoneyManager), nameof(MoneyManager.RpcReader___Server_CreateOnlineTransaction_1419830531));
        }
        static void Prefix(NetworkConnection __2, out Person __state)
        {
            __state = requestActor;
            requestActor = Mod.Net.ActorFor(__2);
        }
        static void Finalizer(Person __state) => requestActor = __state;
    }
    static void Announce(Person actor, FormattableString action, FormattableString neutral)
    {
        Host?.EconomicActivity(actor, actor != null ? action : neutral);
    }

    // The generated Server reader supplies FishNet's actual sender. A stash collection can be automatic.
    // Never attribute a debt repayment to the player whose connection triggered a world update.
    [HarmonyPatch(typeof(Supplier), nameof(Supplier.RpcLogic___ChangeDebt_431000436))]
    internal static class DebtChange
    {
        internal record Before(Authority Session, float Debt, float? Worth);
        static void Prefix(Supplier __instance, float __0, out Before __state)
        {
            __state = null;
            if (Host is not { } host || !float.IsFinite(__0)) return;
            if ((__0 < 0 && Settings.Debt) || (__0 > 0 && Settings.Orders))
                __state = new(host, __instance.Debt, __0 > 0 ? Worth() : null);
        }
        static void Postfix(Supplier __instance, float __0, Before __state)
        {
            if (__state == null || __state.Session != Host) return;
            float after = __instance.Debt, delta = after - __state.Debt;
            if (!float.IsFinite(delta)) return;
            var supplier = Place(__instance.FullName);
            if (delta < 0 && __0 < 0)
                Host.EconomicActivity(null, $"{Cash(-delta)} was paid to {supplier}. Remaining debt is {Cash(after)}.");
            else if (delta > 0 && __0 > 0 && Significant(__0, __state.Worth))
                Announce(requestActor, $"placed an order worth {Cash(__0)} with {supplier}.",
                    $"An order worth {Cash(__0)} was placed with {supplier}.");
        }
    }

    // Receipt creation inside the server's accepted player handover excludes join-time receipt replay.
    internal sealed class Sale
    {
        internal Authority Session;
        internal float? Worth;
        internal float Amount;
        internal Sale Parent;
    }
    static Sale currentSale;
    [HarmonyPatch(typeof(Customer), nameof(Customer.RpcLogic___ProcessHandoverServerSide_3315874220))]
    internal static class Handover
    {
        static void Prefix(bool __1, out Sale __state)
        {
            __state = new() { Parent = currentSale };
            currentSale = __state;
            if (__1 && Host is { } host && Settings.Sales) { __state.Session = host; __state.Worth = Worth(); }
        }
        static void Postfix(Sale __state)
        {
            if (__state.Session != null && __state.Session == Host && Significant(__state.Amount, __state.Worth))
                Announce(requestActor, $"completed a deal worth {Cash(__state.Amount)}.",
                    $"A player completed a deal worth {Cash(__state.Amount)}.");
        }
        static void Finalizer(Sale __state) { if (__state != null) currentSale = __state.Parent; }
    }
    [HarmonyPatch(typeof(ProductManager), nameof(ProductManager.RecordContractReceipt))]
    internal static class Receipt
    {
        static void Postfix(NetworkConnection __0, ContractReceipt __1)
        {
            if (currentSale?.Session != null && __0 == null && __1 != null && __1.CompletedBy == EContractParty.Player)
                currentSale.Amount = __1.AmountPaid;
        }
    }

    // Cart.Buy checks affordability and handover, debits cash or bank, then clears the cart.
    // Only local cash is visible to the host. Bank purchases use the shared ledger below.
    [HarmonyPatch(typeof(Cart), nameof(Cart.Buy))]
    internal static class CashCart
    {
        internal record Before(Authority Host, float Cash, float Price, float? Worth);
        static void Prefix(Cart __instance, out Before __state)
        {
            __state = null;
            if (Host is not { } host || (!Settings.Purchases && !Settings.Orders) || !MoneyManager.InstanceExists) return;
            float amount = __instance.GetPriceSum();
            if (amount > 0) __state = new(host, MoneyManager.Instance.cashBalance, amount, Worth());
        }
        static void Postfix(Cart __instance, Before __state)
        {
            if (__state == null || __state.Host != Host || __instance.cartDictionary.Count != 0) return;
            float debit = __state.Cash - MoneyManager.Instance.cashBalance;
            if (debit <= 0 || Math.Abs(debit - __state.Price) > .015f || !Significant(debit, __state.Worth)) return;
            string place = Place(__instance.Shop.ShopName);
            if (IsSupplierShop(__instance.Shop))
            {
                if (Settings.Orders) Announce(Mod.Net.LocalPerson, $"placed an order of {Cash(debit)} with {place}.",
                    $"An order of {Cash(debit)} was placed with {place}.");
            }
            else if (Settings.Purchases) Announce(Mod.Net.LocalPerson, $"purchased goods for {Cash(debit)} at {place}.",
                $"A purchase of {Cash(debit)} was completed at {place}.");
        }
    }

    // Native Cart.Buy uses exactly "Purchase from " + ShopName for its bank checkout.
    [HarmonyPatch(typeof(MoneyManager), nameof(MoneyManager.RpcLogic___ReceiveOnlineTransaction_1419830531))]
    internal static class BankPurchase
    {
        const string Purchase = "Purchase from ", Delivery = "Delivery from ";
        internal record Before(Authority Host, float Balance, float Price, string Shop, bool Order, float? Worth);
        static void Prefix(MoneyManager __instance, string __0, float __1, float __2, out Before __state)
        {
            __state = null;
            if (Host is not { } host || __0 == null || __1 >= 0 || __2 != 1) return;
            bool order = __0.StartsWith(Delivery, StringComparison.Ordinal);
            if (!order && !__0.StartsWith(Purchase, StringComparison.Ordinal)) return;
            string shop = __0.Substring(order ? Delivery.Length : Purchase.Length);
            var known = ShopInterface.AllShops;
            for (int i = 0; known != null && i < known.Count; i++)
                if (known[i] && known[i].ShopName == shop)
                {
                    order |= IsSupplierShop(known[i]);
                    if (order ? !Settings.Orders : !Settings.Purchases) return;
                    __state = new(host, __instance.onlineBalance, -__1, Place(shop), order, Worth());
                    return;
                }
        }
        static void Postfix(MoneyManager __instance, Before __state)
        {
            if (__state == null || __state.Host != Host || __instance.onlineBalance >= __state.Balance ||
                __instance.onlineBalance != __state.Balance - __state.Price || !Significant(__state.Price, __state.Worth)) return;
            if (__state.Order)
                Announce(requestActor, $"placed an order of {Cash(__state.Price)} at {__state.Shop}.",
                    $"An order of {Cash(__state.Price)} was placed at {__state.Shop}.");
            else
                Announce(requestActor, $"purchased goods for {Cash(__state.Price)} at {__state.Shop}.",
                    $"A purchase of {Cash(__state.Price)} was completed at {__state.Shop}.");
        }
    }
}

