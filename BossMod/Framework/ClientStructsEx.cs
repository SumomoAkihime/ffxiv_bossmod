using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Control.MoveControl;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Group;

namespace BossMod;

internal static class ClientStructsEx
{
    public static unsafe ref MoveControllerEx MovementController(Character* actor) => ref Unsafe.As<MoveController, MoveControllerEx>(ref actor->MoveController);

    public static bool IsValidAllianceMember(this PartyMember member) => (member.Flags & 1) != 0;
}

// awgil e1da3f58d uses the SDK MoveController base and interpolation at 0x1C0.
[StructLayout(LayoutKind.Explicit, Size = 0x440)]
internal partial struct MoveControllerEx
{
    [FieldOffset(0)] public MoveController Original;
    [FieldOffset(0x1C0)] public InterpolationState Interpolation;

    [StructLayout(LayoutKind.Explicit, Size = 0x88)]
    public partial struct InterpolationState
    {
        [FieldOffset(0x10)] public float DesiredRotation;
        [FieldOffset(0x14)] public float OriginalRotation;
        [FieldOffset(0x40)] public bool RotationInterpolationInProgress;
    }
}

[StructLayout(LayoutKind.Explicit, Size = 0x76F0)]
internal unsafe partial struct ControlEx
{
    [FieldOffset(0x7118)] public float BaseMoveSpeed;

    public static ControlEx* Instance() => (ControlEx*)Control.Instance();
}
