using FFXIVClientStructs.FFXIV.Client.UI.Misc;

namespace BossMod.ActionTweaks.CustomCombos;

// FFXIVClientStructs 73c88ae0d115db0d859ffff2a55c106d7e268526, HotbarSlot size 0xE8.
internal static unsafe class HotbarSlotCompat
{
    private delegate void ClearSlotDelegate(RaptureHotbarModule.HotbarSlot* slot);
    private static readonly Lazy<ClearSlotDelegate> ClearSlot = new(() => Marshal.GetDelegateForFunctionPointer<ClearSlotDelegate>(
        Service.SigScanner.ScanText("E8 ?? ?? ?? ?? 44 8B 0B 48 8B CD")));

    public const byte None = 0xFF;
    public static ref byte ApparentActionMode(RaptureHotbarModule.HotbarSlot* slot) => ref *((byte*)slot + 0xE2);
    public static void Clear(RaptureHotbarModule.HotbarSlot* slot) => ClearSlot.Value(slot);
}
