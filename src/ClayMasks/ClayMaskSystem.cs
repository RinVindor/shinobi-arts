using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>
    /// Clay masks + the shared painting kit. Replaces the old ANBU masks (anbumask, anbumaskanimal-*),
    /// which turn into painted clay masks of the nearest shape when their owner joins.
    ///
    /// Flow: clay forming lists only "Faceless mask"; choosing it opens a window with the 10 shapes (client, see
    /// ClayMaskClient). The raw mask is fired in a pit kiln into a blank white mask. Sneak + right-click a fired mask
    /// in hand opens the paint window; the server checks the brush and palette and charges 1 pigment per newly
    /// painted cell (scraping back to bare clay is free), then stores the grid on the mask. Worn and held masks show
    /// the painted texture for everyone (the grid travels with the item stack).
    /// </summary>
    public partial class ClayMaskSystem : ModSystem
    {
        public const string ChannelName = "shinobiarts-claymask";
        ICoreAPI api;
        ICoreServerAPI sapi;
        IServerNetworkChannel serverChannel;

        public override double ExecuteOrder() => 0.46;

        public override void Start(ICoreAPI api)
        {
            this.api = api;
            ClayMaskData.Load(api);
            api.RegisterItemClass("ShinobiClayMask", typeof(ItemClayMask));
            api.RegisterItemClass("ShinobiPaintPalette", typeof(ItemPaintPalette));
            api.Network.RegisterChannel(ChannelName).RegisterMessageType<ClayMaskPaintPacket>().RegisterMessageType<ClayMaskEyesPacket>();
        }

        public override void Dispose()
        {
            serverHarmony?.UnpatchAll(ServerHarmonyId);
            serverHarmony = null;
            if (serverInstance == this) serverInstance = null;
            DisposeClient();
            base.Dispose();
        }

        // ================= Server =================

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            serverChannel = api.Network.GetChannel(ChannelName);
            serverChannel.SetMessageHandler<ClayMaskPaintPacket>(OnPaintSubmit);
            serverChannel.SetMessageHandler<ClayMaskEyesPacket>(OnEyesSubmit);
            serverInstance = this;
            try
            {
                serverHarmony = new Harmony(ServerHarmonyId);
                var beType = AccessTools.TypeByName("Vintagestory.GameContent.BlockEntityClayForm");
                var finish = beType == null ? null : AccessTools.Method(beType, "CheckIfFinished");
                clayFormType = beType;
                selectedRecipeProp = beType == null ? null : AccessTools.Property(beType, "SelectedRecipe");
                if (finish == null || selectedRecipeProp == null) api.Logger.Warning("[shinobiarts] Clay masks: clay forming finish hook not found; eye holes chosen while forming are not cut (sneak + right-click the raw mask instead).");
                else serverHarmony.Patch(finish, prefix: new HarmonyMethod(typeof(ClayMaskSystem), nameof(FinishPrefix)),
                    finalizer: new HarmonyMethod(typeof(ClayMaskSystem), nameof(FinishFinalizer)));
            }
            catch (Exception e) { api.Logger.Error("[shinobiarts] Clay masks: could not patch clay forming finish: {0}", e); }
            PatchFiring(api);
            api.Event.PlayerNowPlaying += p =>
            {
                try { ConvertLegacy(p); }
                catch (Exception e) { sapi.Logger.Warning("[shinobiarts] Clay masks: converting old ANBU masks failed: {0}", e.Message); }
            };
            // /shinobi is created by AdminCommands, so add subcommands once every mod has started.
            api.Event.SaveGameLoaded += () => RegisterCommands(api);
        }

        static void Tell(IServerPlayer p, string msg) => p?.SendMessage(GlobalConstants.GeneralChatGroup, msg, EnumChatType.Notification);
        static void Error(IServerPlayer p, string msg) => p?.SendIngameError("claymask", msg);

        void OnPaintSubmit(IServerPlayer p, ClayMaskPaintPacket pk)
        {
            if (p == null || pk == null) return;
            var inv = p.InventoryManager.GetInventory(pk.InventoryId ?? "");
            if (inv == null || !p.InventoryManager.Inventories.Values.Contains(inv) || pk.SlotId < 0 || pk.SlotId >= inv.Count)
            {
                Error(p, Lang.Get("shinobiarts:paint-err-moved"));
                return;
            }
            var slot = inv[pk.SlotId];
            var stack = slot?.Itemstack;
            string style = ItemClayMask.StyleOf(stack);
            if (!ItemClayMask.IsFired(stack) || style != pk.Style)
            {
                Error(p, Lang.Get("shinobiarts:paint-err-moved"));
                return;
            }
            var next = ClayMaskData.Clean(style, pk.Paint, ItemClayMask.HolesOf(stack));
            var old = ItemClayMask.PaintOf(stack) ?? ClayMaskData.NewPaint();
            var cost = new int[Pigments.Count + 1];
            int scraped = 0;
            for (int i = 0; i < next.Length; i++)
            {
                if (next[i] == old[i]) continue;
                if (next[i] != 0) cost[next[i]]++;
                else scraped++;
            }
            int total = cost.Sum();
            if (total == 0 && scraped == 0) return;
            string err = PaintKit.TryCharge(p, cost);
            if (err != null) { Error(p, err); return; }
            if (ClayMaskData.Painted(next) == 0) stack.Attributes.RemoveAttribute(ClayMaskData.AttrPaint);
            else stack.Attributes.SetBytes(ClayMaskData.AttrPaint, next);
            slot.MarkDirty();
            var used = Enumerable.Range(1, Pigments.Count).Where(id => cost[id] > 0).Select(id => $"{cost[id]} {Pigments.NameOf(id)}");
            Tell(p, total > 0
                ? Lang.Get("shinobiarts:paint-done", total, string.Join(", ", used)) + (scraped > 0 ? " " + Lang.Get("shinobiarts:paint-scraped", scraped) : "")
                : Lang.Get("shinobiarts:paint-scraped", scraped));
        }

        // ================= eye holes =================

        const string ServerHarmonyId = "shinobiarts.claymask.server";
        Harmony serverHarmony;
        static ClayMaskSystem serverInstance;
        /// <summary>Eye holes chosen for the mask being formed at a spot (cleared when it finishes or the clay goes away).</summary>
        readonly Dictionary<string, (string eyes, string side, string style, bool hasOffset, int offX, int offY)> pendingEyes = new();
        static string PosKey(int x, int y, int z, int dim) => x + "," + y + "," + z + "," + dim;

        void OnEyesSubmit(IServerPlayer p, ClayMaskEyesPacket pk)
        {
            if (p == null || pk == null) return;
            string eyes = ClayMaskData.IsEye(pk.Eyes) ? pk.Eyes : null;
            string side = ClayMaskData.NormSide(pk.Side);
            if (pk.Mode == 1)
            {
                var pos = new BlockPos(pk.X, pk.Y, pk.Z, pk.Dim);
                if (!IsClayForm(sapi.World.BlockAccessor.GetBlockEntity(pos))) return;
                if (p.Entity == null || p.Entity.Pos.DistanceTo(pos.ToVec3d().Add(0.5, 0.5, 0.5)) > 12) return;
                string key = PosKey(pk.X, pk.Y, pk.Z, pk.Dim);
                // a packet means the player confirmed; eyes == null is "No eye holes" (remembered as chosen)
                pendingEyes[key] = (eyes, side, pk.Style, pk.HasOffset, ClayMaskData.ClampX(pk.OffsetX), ClayMaskData.ClampY(pk.OffsetY));
                return;
            }
            var inv = p.InventoryManager.GetInventory(pk.InventoryId ?? "");
            if (inv == null || !p.InventoryManager.Inventories.Values.Contains(inv) || pk.SlotId < 0 || pk.SlotId >= inv.Count)
            {
                Error(p, Lang.Get("shinobiarts:paint-err-moved"));
                return;
            }
            var slot = inv[pk.SlotId];
            var stack = slot?.Itemstack;
            if (!ItemClayMask.IsMask(stack) || ItemClayMask.IsFired(stack) || ItemClayMask.StyleOf(stack) != pk.Style)
            {
                Error(p, Lang.Get(ItemClayMask.IsFired(stack) ? "shinobiarts:maskeyes-err-fired" : "shinobiarts:paint-err-moved"));
                return;
            }
            ItemClayMask.SetEyes(stack, eyes, side);
            if (pk.HasOffset) ItemClayMask.SetOffset(stack, pk.OffsetX, pk.OffsetY);
            slot.MarkDirty();
            Tell(p, ItemClayMask.EyesText(stack));
        }

        /// <summary>
        /// Clay forming finish: while vanilla clones the recipe output, give the shared output stack the eye holes chosen
        /// for this spot (the finalizer takes them off again), so the mask comes out cut wherever vanilla puts it.
        /// </summary>
        static Type clayFormType;
        static System.Reflection.PropertyInfo selectedRecipeProp;
        static bool IsClayForm(BlockEntity be) => be != null && clayFormType != null && clayFormType.IsInstanceOfType(be);

        static ItemStack RecipeOutput(object be)
        {
            var recipe = selectedRecipeProp?.GetValue(be);
            if (recipe == null) return null;
            var t = recipe.GetType();
            object output = AccessTools.Field(t, "Output")?.GetValue(recipe) ?? AccessTools.Property(t, "Output")?.GetValue(recipe);
            return (output as JsonItemStack)?.ResolvedItemstack;
        }

        public static void FinishPrefix(BlockEntity __instance, out ItemStack __state)
        {
            __state = null;
            try
            {
                var me = serverInstance;
                if (me == null || __instance?.Api?.Side != EnumAppSide.Server || me.pendingEyes.Count == 0) return;
                var pos = __instance.Pos;
                if (!me.pendingEyes.TryGetValue(PosKey(pos.X, pos.Y, pos.Z, pos.dimension), out var e)) return;
                var outStack = RecipeOutput(__instance);
                if (!ItemClayMask.IsMask(outStack) || ItemClayMask.StyleOf(outStack) != e.style) return;
                ItemClayMask.SetEyes(outStack, e.eyes, e.side);
                if (e.hasOffset) ItemClayMask.SetOffset(outStack, e.offX, e.offY);
                __state = outStack;
            }
            catch { }
        }

        public static Exception FinishFinalizer(BlockEntity __instance, ItemStack __state, Exception __exception)
        {
            try
            {
                if (__state != null) { ItemClayMask.SetEyes(__state, null, null, chosen: false); ItemClayMask.ClearOffset(__state); }
                var me = serverInstance;
                if (me != null && __instance?.Api?.Side == EnumAppSide.Server && me.pendingEyes.Count > 0)
                {
                    var pos = __instance.Pos;
                    if (!IsClayForm(__instance.Api.World.BlockAccessor.GetBlockEntity(pos)))
                        me.pendingEyes.Remove(PosKey(pos.X, pos.Y, pos.Z, pos.dimension));
                }
            }
            catch { }
            return __exception;
        }

        // ================= firing keeps the eye holes =================

        /// <summary>
        /// Pit kiln (BlockEntityPitKiln.OnFired) and beehive kiln (BlockEntityBeeHiveKiln.ConvertItemToBurned) put a
        /// fresh clone of the fired item into the slot, so the raw mask's eye holes were lost. Remember the raw masks
        /// before, copy their eye holes onto the fired masks after. Firepit smelting: ItemClayMask.DoSmelt.
        /// </summary>
        void PatchFiring(ICoreServerAPI api)
        {
            try
            {
                serverHarmony ??= new Harmony(ServerHarmonyId);
                var pit = AccessTools.TypeByName("Vintagestory.GameContent.BlockEntityPitKiln");
                var onFired = pit == null ? null : AccessTools.Method(pit, "OnFired");
                if (onFired == null) api.Logger.Warning("[shinobiarts] Clay masks: pit kiln hook not found; masks fired there lose their eye holes.");
                else serverHarmony.Patch(onFired, prefix: new HarmonyMethod(typeof(ClayMaskSystem), nameof(PitKilnPrefix)),
                    postfix: new HarmonyMethod(typeof(ClayMaskSystem), nameof(PitKilnPostfix)));

                var hive = AccessTools.TypeByName("Vintagestory.GameContent.BlockEntityBeeHiveKiln");
                // 1.22: ConvertItemToBurned(groundStorage, itemSlot, doorOpen); 1.23: fireItemInGroundStorage(groundStorage, itemSlot, doorOpen, forceStandardSmelt)
                var burn = hive == null ? null : AccessTools.Method(hive, "ConvertItemToBurned") ?? AccessTools.Method(hive, "fireItemInGroundStorage");
                if (burn == null || !burn.GetParameters().Any(p => p.Name == "itemSlot" && p.ParameterType == typeof(ItemSlot)))
                    api.Logger.Warning("[shinobiarts] Clay masks: beehive kiln hook not found; masks fired there lose their eye holes.");
                else serverHarmony.Patch(burn, prefix: new HarmonyMethod(typeof(ClayMaskSystem), nameof(BeehiveBurnPrefix)),
                    postfix: new HarmonyMethod(typeof(ClayMaskSystem), nameof(BeehiveBurnPostfix)));
            }
            catch (Exception e) { api.Logger.Error("[shinobiarts] Clay masks: could not patch kiln firing: {0}", e); }
        }

        public static void PitKilnPrefix(BlockEntity __instance, out ItemStack[] __state)
        {
            __state = null;
            try
            {
                var inv = (__instance as IBlockEntityContainer)?.Inventory;
                if (inv == null) return;
                for (int i = 0; i < inv.Count; i++)
                {
                    var s = inv[i]?.Itemstack;
                    if (!ItemClayMask.HasFiringData(s)) continue;
                    __state ??= new ItemStack[inv.Count];
                    __state[i] = s;
                }
            }
            catch { __state = null; }
        }

        public static void PitKilnPostfix(BlockEntity __instance, ItemStack[] __state)
        {
            if (__state == null) return;
            try
            {
                var inv = (__instance as IBlockEntityContainer)?.Inventory;
                if (inv == null) return;
                int kept = 0, lost = 0;
                for (int i = 0; i < __state.Length && i < inv.Count; i++)
                {
                    if (__state[i] == null || inv[i] == null) continue;
                    if (ItemClayMask.CarryOverFiring(__state[i], inv[i].Itemstack)) { inv[i].MarkDirty(); kept++; }
                    else if (!ItemClayMask.IsMask(inv[i].Itemstack) || !ItemClayMask.IsFired(inv[i].Itemstack)) continue;   // not fired (invalid kiln)
                    else lost++;
                }
                if (kept > 0) __instance.MarkDirty(true);
                if (kept + lost > 0)
                    __instance.Api?.Logger.Notification("[shinobiarts] Clay masks: pit kiln at {0} fired {1} mask(s) with eye holes / fit, kept on {2}.", __instance.Pos, kept + lost, kept);
            }
            catch { }
        }

        public static void BeehiveBurnPrefix(ItemSlot itemSlot, out ItemStack __state)
        {
            var s = itemSlot?.Itemstack;
            __state = ItemClayMask.HasFiringData(s) ? s : null;
        }

        public static void BeehiveBurnPostfix(object groundStorage, ItemSlot itemSlot, ItemStack __state)
        {
            if (__state == null) return;
            try
            {
                if (!ItemClayMask.CarryOverFiring(__state, itemSlot?.Itemstack)) return;
                itemSlot.MarkDirty();
                var be = groundStorage as BlockEntity;
                be?.Api?.Logger.Notification("[shinobiarts] Clay masks: beehive kiln fired a mask at {0}, eye holes kept ({1}, offset {2}).", be.Pos, ItemClayMask.EyesOf(itemSlot.Itemstack), ItemClayMask.OffsetOf(itemSlot.Itemstack));
                (groundStorage as BlockEntity)?.MarkDirty(true);
            }
            catch { }
        }

        // ================= old ANBU masks =================

        /// <summary>Old ANBU mask code -> legacy key in claymasks.json ("anbumask", "anbumask-cat", ...), or null.</summary>
        static string LegacyKey(AssetLocation code)
        {
            if (code == null || code.Domain != "shinobiarts") return null;
            if (code.Path == "anbumask") return "anbumask";
            if (code.Path.StartsWith("anbumaskanimal-")) return "anbumask-" + code.Path.Substring("anbumaskanimal-".Length);
            return null;
        }

        /// <summary>Turns old ANBU masks in a player's inventories (worn ones too) into painted clay masks. Returns how many changed.</summary>
        public int ConvertLegacy(IServerPlayer player)
        {
            int changed = 0;
            var invs = player?.InventoryManager?.Inventories;
            if (invs == null) return 0;
            foreach (var inv in invs.Values)
            {
                if (inv == null || inv.ClassName == "creative") continue;
                int count;
                try { count = inv.Count; } catch { continue; }
                for (int i = 0; i < count; i++)
                {
                    ItemSlot slot;
                    try { slot = inv[i]; } catch { continue; }
                    var stack = slot?.Itemstack;
                    string key = LegacyKey(stack?.Collectible?.Code);
                    if (key == null || !ClayMaskData.Legacy.TryGetValue(key, out var leg)) continue;
                    var item = sapi.World.GetItem(new AssetLocation("shinobiarts", "claymask-fired-" + leg.style));
                    if (item == null) continue;
                    var n = new ItemStack(item, Math.Max(1, stack.StackSize));
                    n.Attributes.SetBytes(ClayMaskData.AttrPaint, (byte[])leg.paint.Clone());
                    slot.Itemstack = n;
                    slot.MarkDirty();
                    changed++;
                }
            }
            if (changed > 0)
                sapi.Logger.Notification("[shinobiarts] Turned {0} old ANBU mask stack(s) of {1} into clay masks.", changed, player.PlayerName);
            return changed;
        }

        // ================= commands =================

        static TextCommandResult Ok(string m) => TextCommandResult.Success(m);
        static TextCommandResult Fail(string m) => TextCommandResult.Error(m);
        IServerPlayer FindOnline(string name) => sapi.World.AllOnlinePlayers.FirstOrDefault(x => string.Equals(x.PlayerName, name, StringComparison.OrdinalIgnoreCase)) as IServerPlayer;

        void RegisterCommands(ICoreServerAPI api)
        {
            var root = api.ChatCommands.Get("shinobi");
            if (root == null) { api.Logger.Warning("[shinobiarts] Clay masks: /shinobi missing, no mask commands."); return; }
            var p = api.ChatCommands.Parsers;
            root.BeginSubCommand("mask").WithDescription(
                    "Clay mask tests: mask styles | give <player> <style> [raw|blank|old] (old = painted like the old ANBU mask of that shape) | convert [player] (turn old ANBU masks into clay masks now) | info (the mask in your hand) | eyes <template|none|list> [both|left|right] (cut eye holes in the mask in your hand, raw or fired; paint on cut cells is removed) | offset <up> [right] (where the mask in your hand sits on the face, in cells; 'offset auto' = line the holes up with the eyes)")
                .WithArgs(p.Word("styles|give|convert|info|eyes|offset"), p.OptionalWord("player"), p.OptionalWord("style"), p.OptionalWord("kind"))
                .HandleWith(OnMaskCmd).EndSubCommand();
            root.BeginSubCommand("paintkit").WithDescription(
                    "Painting kit test: paintkit <player> [charges] gives a fude brush and a pigment palette with every colour (default " + Pigments.MaxPerPigment + " each).")
                .WithArgs(p.Word("player"), p.OptionalInt("charges", Pigments.MaxPerPigment))
                .HandleWith(OnPaintKitCmd).EndSubCommand();
        }

        TextCommandResult OnMaskCmd(TextCommandCallingArgs a)
        {
            string sub = (string)a[0];
            string who = a.Parsers[1].IsMissing ? null : (string)a[1];
            switch (sub)
            {
                case "styles":
                    return Ok("Clay mask shapes: " + string.Join(", ", ClayMaskData.Styles.Select(s => $"{s} ({ClayMaskData.ClayFor(s)} clay, {ClayMaskData.CellCount(s)} cells)")));
                case "give":
                    {
                        var t = who == null ? a.Caller.Player as IServerPlayer : FindOnline(who);
                        if (t == null) return Fail("No such online player.");
                        string style = a.Parsers[2].IsMissing ? "faceless" : (string)a[2];
                        if (!ClayMaskData.IsStyle(style)) return Fail("Unknown shape. Use: " + string.Join(", ", ClayMaskData.Styles));
                        string kind = a.Parsers[3].IsMissing ? "blank" : (string)a[3];
                        var item = sapi.World.GetItem(new AssetLocation("shinobiarts", "claymask-" + (kind == "raw" ? "raw" : "fired") + "-" + style));
                        if (item == null) return Fail("Mask item missing.");
                        var s = new ItemStack(item);
                        if (kind == "old")
                        {
                            var leg = ClayMaskData.Legacy.Values.FirstOrDefault(l => l.style == style);
                            if (leg.paint == null) return Fail("No old ANBU mask had that shape. Old masks map to: " + string.Join(", ", ClayMaskData.Legacy.Select(kv => kv.Key + " -> " + kv.Value.style)));
                            s.Attributes.SetBytes(ClayMaskData.AttrPaint, (byte[])leg.paint.Clone());
                        }
                        if (!t.InventoryManager.TryGiveItemstack(s, true)) sapi.World.SpawnItemEntity(s, t.Entity.Pos.XYZ);
                        return Ok($"Gave {t.PlayerName} a {kind} {style} mask.");
                    }
                case "convert":
                    {
                        var t = who == null ? a.Caller.Player as IServerPlayer : FindOnline(who);
                        if (t == null) return Fail("No such online player.");
                        int n = ConvertLegacy(t);
                        return Ok(n == 0 ? $"{t.PlayerName} has no old ANBU masks." : $"Turned {n} old ANBU mask stack(s) of {t.PlayerName} into clay masks.");
                    }
                case "info":
                    {
                        var s = (a.Caller.Player as IServerPlayer)?.InventoryManager?.ActiveHotbarSlot?.Itemstack;
                        if (!ItemClayMask.IsMask(s)) return Fail("Hold a clay mask.");
                        var paint = ItemClayMask.PaintOf(s);
                        var sb = new StringBuilder();
                        sb.Append($"{s.Collectible.Code}: {ClayMaskData.Painted(paint)} of {ClayMaskData.CellCount(ItemClayMask.StyleOf(s))} cells painted");
                        if (paint != null)
                        {
                            var per = new int[Pigments.Count + 1];
                            foreach (var b in paint) if (b > 0 && b <= Pigments.Count) per[b]++;
                            sb.Append(" (" + string.Join(", ", Enumerable.Range(1, Pigments.Count).Where(i => per[i] > 0).Select(i => $"{Pigments.CodeOf(i)} {per[i]}")) + ")");
                        }
                        sb.Append(", key " + ClayMaskData.Key(paint));
                        sb.Append(", eye holes: " + (ItemClayMask.EyesOf(s) == null ? "none" : ItemClayMask.EyesOf(s) + " (" + ItemClayMask.SideOf(s) + ")"));
                        var off = ItemClayMask.OffsetOf(s);
                        sb.Append($", sits on the face: x {off.x}, y {off.y} cells (" + ItemClayMask.OffsetText(off.x, off.y) + ")"
                            + (ItemClayMask.HasOffset(s) ? "" : $", not stored: default for its eye holes, auto {ClayMaskData.AutoOffset(ItemClayMask.EyesOf(s), ItemClayMask.SideOf(s))}"));
                        return Ok(sb.ToString());
                    }
                case "eyes":
                    {
                        if (who == null || who == "list") return Ok("Eye hole templates: " + string.Join(", ", ClayMaskData.Eyes) + ". Sides: both, left, right (the wearer's).");
                        var plr = a.Caller.Player as IServerPlayer;
                        var slot = plr?.InventoryManager?.ActiveHotbarSlot;
                        var s = slot?.Itemstack;
                        if (!ItemClayMask.IsMask(s)) return Fail("Hold a clay mask.");
                        if (who != "none" && !ClayMaskData.IsEye(who)) return Fail("Unknown eye template. Use: none, " + string.Join(", ", ClayMaskData.Eyes));
                        string side = a.Parsers[2].IsMissing ? "both" : (string)a[2];
                        if (side != "both" && side != "left" && side != "right") return Fail("Side must be both, left or right.");
                        ItemClayMask.SetEyes(s, who == "none" ? null : who, side);
                        var paint = ItemClayMask.PaintOf(s);
                        if (paint != null)
                        {
                            var clean = ClayMaskData.Clean(ItemClayMask.StyleOf(s), paint, ItemClayMask.HolesOf(s));
                            if (ClayMaskData.Painted(clean) == 0) s.Attributes.RemoveAttribute(ClayMaskData.AttrPaint);
                            else s.Attributes.SetBytes(ClayMaskData.AttrPaint, clean);
                        }
                        slot.MarkDirty();
                        return Ok(ItemClayMask.EyesText(s));
                    }
                case "offset":
                    {
                        var plr = a.Caller.Player as IServerPlayer;
                        var slot = plr?.InventoryManager?.ActiveHotbarSlot;
                        var s = slot?.Itemstack;
                        if (!ItemClayMask.IsMask(s)) return Fail("Hold a clay mask.");
                        if (who == null) { var o = ItemClayMask.OffsetOf(s); return Ok($"Mask sits {ItemClayMask.OffsetText(o.x, o.y)} (x {o.x}, y {o.y}). Use: mask offset <up> [right] | mask offset auto"); }
                        if (who == "auto") ItemClayMask.ClearOffset(s);
                        else
                        {
                            if (!int.TryParse(who, out int up)) return Fail("Use: mask offset <up> [right], whole cells (negative = down / left), or mask offset auto.");
                            int right = 0;
                            if (!a.Parsers[2].IsMissing && !int.TryParse((string)a[2], out right)) return Fail("Right must be a whole number.");
                            ItemClayMask.SetOffset(s, right, up);
                        }
                        slot.MarkDirty();
                        var n = ItemClayMask.OffsetOf(s);
                        return Ok($"Mask now sits {ItemClayMask.OffsetText(n.x, n.y)} (x {n.x}, y {n.y}" + (ItemClayMask.HasOffset(s) ? ")." : ", default for its eye holes).") + " Take it off and put it on again to see it.");
                    }
            }
            return Fail("Use: mask styles | give | convert | info | eyes | offset");
        }

        TextCommandResult OnPaintKitCmd(TextCommandCallingArgs a)
        {
            var t = FindOnline((string)a[0]);
            if (t == null) return Fail("No such online player.");
            int charges = Math.Clamp((int)a[1], 1, Pigments.MaxPerPigment);
            var brush = sapi.World.GetItem(new AssetLocation("shinobiarts", PaintKit.BrushCode));
            var pal = sapi.World.GetItem(new AssetLocation("shinobiarts", "paintpalette-fired"));
            if (brush == null || pal == null) return Fail("Brush or palette item missing.");
            var ps = new ItemStack(pal);
            for (int id = 1; id <= Pigments.Count; id++) ItemPaintPalette.SetCharges(ps, id, charges);
            foreach (var s in new[] { new ItemStack(brush), ps })
                if (!t.InventoryManager.TryGiveItemstack(s, true)) sapi.World.SpawnItemEntity(s, t.Entity.Pos.XYZ);
            return Ok($"Gave {t.PlayerName} a fude brush and a palette with {charges} of every pigment.");
        }
    }
}
