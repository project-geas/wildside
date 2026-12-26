// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;
using Wol.Games.WildArms.Scripts;

namespace Wol.Games.Wild3;

/// <summary>
/// A stage transition requested by event opcode <c>0x10</c>: the target stage module, map slice, spawn coordinates
/// and facing angle in the disc's own signed half-words.
/// </summary>
public readonly record struct Wild3EventWarp(
    short StageModule,
    short MapSlice,
    short X,
    short Y,
    short Z,
    short Rotation);

/// <summary>Retail overworld landmark entry action decoded from a Stage 0 (<c>STG/STGEVTD.BIN</c>) event script (<c>Op 0x10</c> warp or <c>Op 0x1C</c> battle).</summary>
public readonly record struct Wild3OverworldEntryTarget(int EntryIndex, Wild3EventWarp? Warp, int BattleFormationId = -1, int BattleArenaId = -1);

/// <summary>A screen fade requested by event opcode <c>0x0F</c>.</summary>
public readonly record struct Wild3EventFade(sbyte Mode, byte R, byte G, byte B, byte A, byte Frames);

/// <summary>An actor placement requested by event opcode <c>0x11</c>.</summary>
public readonly record struct Wild3EventActorPlacement(
    short ActorId,
    short X,
    short Y,
    short Z,
    short Rotation,
    short AnimId,
    short Speed,
    short Flags);

/// <summary>
/// Wild Arms 3's retail event script virtual machine: the 36-opcode bytecode interpreter (<c>0x00</c>–<c>0x23</c>)
/// and expression evaluator (<c>0x00</c>–<c>0x2A</c>) read from <c>SCUS_972.03</c> (<c>0x002B51C0</c>,
/// <c>0x002B4EE0</c>, <c>0x002B4F90</c>).
/// <para>
/// Every opcode is declared and implemented once in <see cref="Opcodes"/> and applies uniformly to every event
/// script across all 78 stage images of <c>STG/STGEVTD.BIN</c>.
/// </para>
/// </summary>
public sealed class Wild3EventVm
{
    /// <summary>The interpreter's name, reported in faults.</summary>
    public const string Name = "wild3.event";

    /// <summary>How many opcodes the retail dispatch table at <c>0x002B51C0</c> defines (<c>0x00</c>–<c>0x23</c>).</summary>
    public const int OpcodeCount = 36;

    /// <summary>Maximum Gella enforced by expression write <c>0x21</c> (<c>0x0098967F</c>).</summary>
    public const int MaxGella = 9_999_999;

    /// <summary>Call target sentinel (<c>0xFFFFFE</c>) that opcode <c>0x01</c> treats as a no-op call.</summary>
    private const uint NoOpCallTarget = 0xFFFFFE;

    private readonly struct LoopFrame(int startOffset, int endOffset)
    {
        public int StartOffset { get; } = startOffset;
        public int EndOffset { get; } = endOffset;
    }

    private readonly List<LoopFrame> _loops = [];
    private readonly List<int> _args = [];
    private readonly List<int> _argFrames = [];
    private readonly List<Wild3EventActorPlacement> _placedActors = [];
    private readonly int[] _actorFacings = new int[128];
    private readonly Dictionary<int, int> _actorExpressions = [];
    private readonly int[] _actorAnims = new int[128];
    private readonly bool[] _actorVisible = new bool[128];
    private readonly bool[] _actorMoving = new bool[128];
    private readonly (float X, float Y, float Z)[] _actorPositions = new (float, float, float)[128];
    private readonly (float X, float Y, float Z)[] _actorInitialPositions = new (float, float, float)[128];
    private readonly bool[] _actorHasInitialPosition = new bool[128];
    private readonly int[] _actorInitialFacings = new int[128];
    private readonly (float X, float Y, float Z)[] _actorEulerRad = new (float, float, float)[128];
    private readonly (int R, int G, int B)[] _actorTints = new (int, int, int)[128];
    private readonly int[] _actorAlphas = new int[128];
    private readonly (int X, int Y, int Z)[] _actorScales = new (int, int, int)[128];
    private readonly short[,] _actorFlagWords = new short[128, 4];
    private readonly int[] _actorAnimSpeeds = new int[128];
    private readonly int[] _actorAnimFrames = new int[128];
    private readonly bool[] _actorFlagBit2 = new bool[128];
    private readonly bool[] _partyFlagBit1 = new bool[16];
    private readonly bool[] _actorChestOpened = new bool[128];
    private readonly bool[] _actorShadowFlags = new bool[128];
    private readonly short[,] _actorTriggerBoxes = new short[128, 9];
    private readonly byte[] _actorMeshFlags = new byte[128];
    private readonly (short U, short V)[] _textureUvOffsets = new (short, short)[64];
    private readonly short[] _puzzleMonitorActors = new short[8];
    private readonly bool[] _actorFlagBit1 = new bool[128];
    private readonly short[] _actorExtraParam = new short[128];
    private readonly List<TimedHookTask> _timedHooks = [];
    private int _sceneTintFramesRemaining;

    private enum TimedHookKind
    {
        ChestOpen,
        ActorAxisRotate,
        ScreenFadeOverlay,
        ActorAlphaFade,
        SceneAmbientFade,
        ScreenVignette,
        ObjectShatter,
        RepeatingSfx,
        CameraFocalZoom,
        CameraTargetGlide,
        CameraTargetEasePlayer,
        ActorTintFade,
        ActorBounceDrop,
        ActorFadeDespawn,
        ActorScaleFade,
        PlayerJumpArc,
        ActorTremor,
        DelayedEventTrigger,
        ActorOneShotAnim,
        LightVectorFade,
        LightColorFade,
        ActorLinearMove,
        ActorBlink,
        CameraRollFade,
        ActorWaypointPath,
        BackgroundVisualEffect,
        RetailPersistentHook,
    }

    private sealed class TimedHookTask
    {
        public TimedHookKind Kind;
        public int HookId;
        public int ActorId;
        public int Axis;
        public int Phase;
        public int RemainingFrames;
        public int TotalFrames;
        public int ElapsedFrames;
        public int HoldFrames;
        public int FadeOutFrames;
        public int Bank;
        public int SoundId;
        public int DelayFrames;
        public int IntervalFrames;
        public int RepeatCount;
        public float Value0;
        public float Value1;
        public float Value2;
        public float Value3;
        public float Delta0;
        public float Delta1;
        public float Delta2;
        public float Target0;
        public float Target1;
        public float Target2;
        public float Target3;
        public (float X, float Y, float Z, int SegmentFrames)[]? Waypoints;
    }

    /// <summary>
    /// One live global event hook, mirroring a slot of the retail hook-state pool
    /// (<c>SCUS_972.03 0x005CC550</c>, 64 slots of <c>0x90</c> bytes). Retail frees a hook's
    /// slot before allocating a new one for the same id (<c>0x001A3BE0</c> frees, <c>0x001A3C50</c>
    /// allocates), so re-issuing a hook replaces the previous instance instead of stacking a
    /// second one. A hook leaves the pool only when its own tick routine writes
    /// <c>sh zero,128(slot)</c>.
    /// </summary>
    public sealed class RetailHookSlot
    {
        /// <summary>The global hook id this slot belongs to, or 0 when the slot is free.</summary>
        public int HookId { get; internal set; }

        /// <summary>The actor the hook was issued for.</summary>
        public int ActorId { get; internal set; }

        /// <summary>How many frames the hook's tick has run.</summary>
        public int Counter { get; internal set; }

        /// <summary>The frame count the hook ends on, or 0 when it never ends on its own.</summary>
        public int Limit { get; internal set; }

        /// <summary>True when the hook never clears its own slot, as retail's 2034/2071/2097/2150 do not.</summary>
        public bool Persistent { get; internal set; }

        /// <summary>The hook's first script argument, as retail stores it in the slot.</summary>
        public int Arg0 { get; internal set; }

        /// <summary>The hook's second script argument, as retail stores it in the slot.</summary>
        public int Arg1 { get; internal set; }

        /// <summary>The hook's third script argument, as retail stores it in the slot.</summary>
        public int Arg2 { get; internal set; }

        /// <summary>The hook's fourth script argument, as retail stores it in the slot.</summary>
        public int Arg3 { get; internal set; }

        /// <summary>The hook's fifth script argument, as retail stores it in the slot.</summary>
        public int Arg4 { get; internal set; }

        /// <summary>The hook's sixth script argument, as retail stores it in the slot.</summary>
        public int Arg5 { get; internal set; }

        /// <summary>
        /// The countdown the hook's own tick decrements each frame, as retail's hook 2111 does
        /// (<c>SCUS_972.03 0x001B5874</c>: subu v0,v0,v1 with the step in <c>slot+0x04</c>).
        /// </summary>
        public int Countdown { get; internal set; }

        /// <summary>The amount the countdown loses each frame.</summary>
        public int CountdownStep { get; internal set; }

        /// <summary>
        /// True when the hook releases its slot at a countdown of zero, as retail's hook <c>2111</c>
        /// does (<c>0x001B587C</c>), and false when it releases only below zero, as retail's hook
        /// <c>2071</c> does (<c>0x001AC580</c>: bgez skips the release while the countdown is not negative).
        /// </summary>
        public bool CountdownStopAtZero { get; internal set; }

        /// <summary>
        /// The hook's first stored float, as retail keeps one beside the words (SCUS_972.03
        /// 0x001AC488 stores V[2] divided by 4096 as a float at the slot's <c>+0x04</c>).
        /// </summary>
        public float Value0 { get; internal set; }

        /// <summary>
        /// The drift angles of hook <c>2133</c>, in radians: the step the actor's X angle takes
        /// each frame and the step its Z angle takes (SCUS_972.03 0x001B8578 stores them at the
        /// slot's <c>+0x14</c> and <c>+0x18</c>), and the step its height takes
        /// (<c>+0x30</c>, halved by the tick).
        /// </summary>
        public float DriftAngleX { get; internal set; }

        /// <summary>The step hook <c>2133</c>'s actor's Z angle takes each frame.</summary>
        public float DriftAngleZ { get; internal set; }

        /// <summary>The step hook <c>2133</c>'s actor rises by each frame.</summary>
        public float DriftRise { get; internal set; }

        /// <summary>The heading hook <c>2133</c> drew, in radians.</summary>
        public float DriftHeading { get; internal set; }

        /// <summary>The distance hook <c>2133</c>'s actor drifts by each frame.</summary>
        public float DriftDistance { get; internal set; }

        /// <summary>The height hook <c>2133</c>'s actor rises by.</summary>
        public float DriftHeight { get; internal set; }

        /// <summary>The step hook <c>2133</c>'s heading advances by each frame.</summary>
        public float DriftStep { get; internal set; }

        /// <summary>True while the slot still belongs to a live hook.</summary>
        public bool Live => HookId != 0;
    }

    /// <summary>The live retail hook slots, in the order the retail pool hands them out.</summary>
    private readonly List<RetailHookSlot> _retailHookSlots = [];

    /// <summary>The retail hook slots that are still live, in allocation order.</summary>
    public IReadOnlyList<RetailHookSlot> RetailHookSlots => _retailHookSlots;

    /// <summary>
    /// Installs a global event hook the way retail does: any live slot for the same hook id is
    /// released first, then a fresh slot takes its place.
    /// </summary>
    private RetailHookSlot InstallRetailHook(int hookId, int actorId, bool persistent, int limit)
    {
        _retailHookSlots.RemoveAll(s => s.HookId == hookId);
        var slot = new RetailHookSlot
        {
            HookId = hookId,
            ActorId = actorId,
            Persistent = persistent,
            Limit = limit,
        };
        _retailHookSlots.Add(slot);
        return slot;
    }

    /// <summary>Releases a retail hook slot, as a hook's tick does when it finishes.</summary>
    private void ReleaseRetailHook(RetailHookSlot slot)
    {
        slot.HookId = 0;
        _retailHookSlots.Remove(slot);
    }
    private readonly List<int> _trace = [];
    private readonly int[] _localItems = new int[Wild3Catalog.ItemCount];
    private short _currentEventFlag0 = -1;
    private short _currentEventFlag1 = -1;
    private readonly Random _random;
    private readonly Wild3World? _world;
    private readonly Wild3Catalog? _catalog;
    private readonly IReadOnlyList<Wild3ItemRecord>? _itemRecords;
    private Wild3EventImage? _currentImage;
    private int _loopWraps;

    private int _accumulator;
    private int _localGella;
    private short _speakerId = -1;

    /// <summary>The names the scene's speakers were last given, by the window's speaker number.</summary>
    private readonly Dictionary<int, string> _speakerNames = [];
    private byte _windowMode;

    /// <summary>The single opcode table for all Wild Arms 3 event scripts.</summary>
    public ScriptOpcodeTable Opcodes { get; } = new(Name);

    /// <summary>The most recent stage transition requested by opcode <c>0x10</c>, if any.</summary>
    public Wild3EventWarp? PendingWarp { get; private set; }

    /// <summary>The most recent screen fade requested by opcode <c>0x0F</c>, if any.</summary>
    public Wild3EventFade? ActiveFade { get; private set; }

    /// <summary>Actors placed during the current event run by opcode <c>0x11</c>.</summary>
    public IReadOnlyList<Wild3EventActorPlacement> PlacedActors => _placedActors;

    /// <summary>The most recent effect/battle request id from opcode <c>0x1C</c>, or -1 if none.</summary>
    public int LastEffectOrBattle { get; private set; } = -1;

    /// <summary>The most recent stage module hook id invoked by opcode <c>0x0E</c>, or -1 if none.</summary>
    public int LastStageHook { get; private set; } = -1;

    /// <summary>Optional callback invoked whenever opcode <c>0x0E</c> triggers a stage module hook.</summary>
    public Action<ushort>? OnStageHook { get; set; }

    /// <summary>Most recent camera target set by opcode <c>0x16</c>, if any.</summary>
    public WildArmsCamera? LastCamera { get; private set; }

    /// <summary>Total instructions executed since the last <see cref="ResetExecutionState"/>.</summary>
    public int ExecutedInstructions { get; private set; }

    /// <summary>Peak subroutine call depth observed during execution.</summary>
    public int MaxCallDepth { get; private set; }

    /// <summary>When true, records every fetched program counter offset in <see cref="TraceLog"/>.</summary>
    public bool EnableTrace { get; set; }

    /// <summary>Program counter offsets recorded when <see cref="EnableTrace"/> is enabled.</summary>
    public IReadOnlyList<int> TraceLog => _trace;

    private int _previousBgmId = -1;

    /// <summary>Most recent BGM track ID requested by opcode <c>0x1B</c>, or -1 if none.</summary>
    public int CurrentBgmId { get; private set; } = -1;

    /// <summary>Most recent window opened by opcode <c>0x03</c>, if any.</summary>
    public WildArmsWindow? CurrentWindow { get; private set; }

    /// <summary>Most recent actor animation requested by opcode <c>0x15</c>, if any.</summary>
    public WildArmsActorAnimation? LastActorAnimation { get; private set; }

    /// <summary>Most recent scene tint requested by opcodes <c>0x16</c> / <c>0x1F</c>, if any.</summary>
    public WildArmsSceneTint? LastSceneTint { get; private set; }
    public WildArmsStageFog? LastStageFog { get; private set; }

    /// <summary>Most recent screen overlay requested by opcode <c>0x1E</c>, if any.</summary>
    public WildArmsScreenOverlay? ActiveScreenOverlay { get; private set; }

    /// <summary>Most recent scripted effect requested by opcode <c>0x1C</c>, if any.</summary>
    public WildArmsScriptEffect? LastScriptEffect { get; private set; }

    /// <summary>Most recent subsystem id invoked by opcode <c>0x21</c>, or -1 if none.</summary>
    public int LastSubsystem { get; private set; } = -1;

    /// <summary>Most recent party roster or scripted action target list configured by opcode <c>0x23</c> / hook <c>2038</c>.</summary>
    public WildArmsPartyRoster? LastPartyRoster { get; private set; }

    /// <summary>Most recent scripted in-cutscene battle action ID set by opcode <c>0x22</c> (<c>0x177250</c>), or -1 if none.</summary>
    public int LastScriptBattleAction { get; private set; } = -1;

    /// <summary>Caster actor slot passed to the most recent opcode <c>0x23</c> (<c>0x1772E0</c>), or -1 if none.</summary>
    public int LastScriptActionCaster { get; private set; } = -1;

    /// <summary>Target actor count (1..4) computed by opcode <c>0x23</c> (<c>0x1772E0</c>).</summary>
    public int LastScriptActionTargetCount { get; private set; }

    /// <summary>Pending stage module preloaded by global hook <c>2026</c> (<c>0x001a6c90 -> 0x664898</c>), or -1.</summary>
    public int PendingPreloadStageModule { get; private set; } = -1;

    /// <summary>Pending map slice preloaded by global hook <c>2026</c> (<c>0x001a6c90 -> 0x66489A</c>), or -1.</summary>
    public int PendingPreloadMapSlice { get; private set; } = -1;

    /// <summary>True while field Radar/Search is active via global hook <c>2088</c> (<c>0x001b1080 -> 0x6645A8</c>).</summary>
    public bool RadarActive { get; set; }

    /// <summary>True when global hook <c>2057</c> (<c>0x0012ecd0</c>) cancelled all active field tools during this run.</summary>
    public bool ActiveFieldToolsCleared { get; private set; }

    /// <summary>Player flag bit 2 controlled by global hook <c>2171</c> (<c>0x001c38c0 -> player+0x160 bit 2</c>).</summary>
    public bool PlayerFlagBit2 { get; private set; }

    /// <summary>Field interactivity readiness queried by global hook <c>2142</c> (<c>0x001ba800</c>).</summary>
    public bool FieldInteractive { get; set; } = true;

    /// <summary>Controller input bitmask queried by global hooks <c>2001</c> (<c>0x00800000</c>) and <c>2109</c> (<c>0x0800</c>).</summary>
    public int FieldInputFlags { get; set; }

    /// <summary>Most recent retail PSS movie register <c>V[0]</c> (82..98) requested by global hooks <c>2103</c>/<c>2114</c> (<c>0x001B40C0</c>/<c>0x001B4200</c>), or -1.</summary>
    public int LastRequestedMovieId { get; private set; } = -1;

    /// <summary>True when global hook <c>2114</c> (<c>0x001B4200</c>) armed scripted PSS movie playback (<c>0x20000000</c> flag).</summary>
    public bool ScriptMovieActive { get; private set; }

    /// <summary>Cutscene camera lock flag cleared by global hook <c>2040</c> (<c>0x001A8830 -> 0x668DD2</c>).</summary>
    public bool CutsceneLockFlag { get; set; }

    /// <summary>Event pause/lock flag set by global hook <c>2041</c> (<c>0x001A8840 -> 0x664578</c>).</summary>
    public bool EventPauseFlag { get; private set; }

    /// <summary>Index of the event script entry most recently started via <see cref="Start"/>, or -1 if none.</summary>
    public int CurrentEventIndex { get; private set; } = -1;
    /// <summary>Retail active event actor ID (<c>SCUS_972.03 0x006640B2 / 0x00172E70</c>), used when opcodes pass <c>actor == -1</c>.</summary>
    public short CurrentEventActorId { get; private set; } = -1;
    /// <summary>Sets <see cref="CurrentEventActorId"/> (<c>0x006640B2</c>) for scripts launched against a specific actor.</summary>
    public void SetCurrentEventActorId(short actorId) => CurrentEventActorId = actorId;

    /// <summary>Stage motion/speed parameter written by global hook <c>2092</c> (<c>0x001B1350 -> 0x66460C</c>) and local hooks <c>d03:26</c>/<c>d32:27</c>.</summary>
    public short StageMotionParam { get; private set; }

    /// <summary>Updates <see cref="StageMotionParam"/> (<c>0x66460C</c>) from a stage-local hook.</summary>
    public void SetStageMotionParam(short value) => StageMotionParam = value;

    /// <summary>Shared battle/stage state register (<c>0x00576690</c>) read/written by local hooks <c>d13:33/34</c> and <c>d03:36</c>.</summary>
    public short BattleStageParam { get; private set; } = 1;

    /// <summary>Updates <see cref="BattleStageParam"/> (<c>0x00576690</c>) from a stage-local hook.</summary>
    public void SetBattleStageParam(short value) => BattleStageParam = value;

    /// <summary>True when global hook <c>2003</c> (<c>0x001A44C0</c>) requested an immediate camera eye/target snap.</summary>
    public bool CameraSnapRequested { get; private set; }

    /// <summary>Cutscene camera eye position maintained by global hook <c>2022</c> (<c>0x001A6260 -> 0x669120</c>).</summary>
    public (float X, float Y, float Z) CameraEye { get; private set; }

    /// <summary>Cutscene camera look-at target maintained by global hook <c>2023</c> (<c>0x001A6510 -> 0x669130</c>).</summary>
    public (float X, float Y, float Z) CameraTarget { get; private set; }

    /// <summary>Actor slot focused by global hook <c>2024</c> (<c>0x001A67C0</c>), or -1 if none.</summary>
    public int CameraFocusActor { get; private set; } = -1;

    /// <summary>Saved return spawn point (<c>X, Y, Z, RotYRad</c>) written by global hook <c>2141</c> (<c>0x001BA710 -> 0x668DA4..0x668DB0</c>).</summary>
    public (float X, float Y, float Z, float RotYRad) SavedReturnPoint { get; private set; }

    /// <summary>Current active render camera eye synced by host for hook <c>2012</c> (<c>0x001A5090</c>).</summary>
    public (float X, float Y, float Z) ActiveCameraEye { get; set; }

    /// <summary>Camera eye saved by hook <c>2013</c> (<c>0x001A50C0</c>) and restored by hooks <c>2015</c>/<c>2016</c>.</summary>
    public (float X, float Y, float Z) SavedCameraEye { get; private set; }

    /// <summary>Camera look-at target saved by hook <c>2013</c> (<c>0x001A50C0</c>) and restored by hooks <c>2015</c>/<c>2016</c>.</summary>
    public (float X, float Y, float Z) SavedCameraTarget { get; private set; }

    /// <summary>True once hook <c>2013</c> has captured a camera snapshot.</summary>
    public bool HasSavedCamera { get; private set; }

    /// <summary>Current camera Euler rotation in radians, queried in PS2 units by hook <c>2161</c> (<c>0x001C2960</c>).</summary>
    public (float X, float Y, float Z) CameraRotationRad { get; set; }

    /// <summary>Vertical camera FOV in degrees updated by hook <c>2054</c> (<c>0x001AA000</c>).</summary>
    public float CameraFovDegrees { get; private set; } = 45f;

    /// <summary>Camera focal length updated by hook <c>2122</c> (<c>0x001B74B0</c>).</summary>
    public float CameraFocalLength { get; set; } = 512f;

    /// <summary>Stage default camera focal length restored when hook <c>2122</c> receives <c>V[1] == -1</c>.</summary>
    public float DefaultCameraFocalLength { get; set; } = 512f;

    /// <summary>Remaining camera quake frames started by hook <c>2037</c> (<c>0x001A8200</c>).</summary>
    public int CameraShakeFrames { get; private set; }

    /// <summary>Camera quake intensity started by hook <c>2037</c> or stage quake hooks.</summary>
    public float CameraShakeIntensity { get; private set; }

    /// <summary>Starts or stops field camera shake (<c>SCUS_972.03 0x0012EB10</c> / <c>0x0012EE30</c> / <c>d14:8</c>).</summary>
    public void SetCameraShake(int frames, float intensity = 10f)
    {
        CameraShakeFrames = Math.Max(0, frames);
        CameraShakeIntensity = frames > 0 ? Math.Max(0.5f, intensity) : 0f;
    }

    /// <summary>Scene fog/ambient RGB state controlled by hook <c>2073</c> (<c>0x001ACA80</c>).</summary>
    public (int Mode, int R, int G, int B, int Param) SceneAmbientColor { get; private set; } = (0, 255, 255, 255, 0);

    /// <summary>Field brightness RGB (12-bit fixed point, 4096 = 1.0) set by hook <c>2029</c> and queried by hook <c>2135</c> (<c>V[1]==9999</c>).</summary>
    public (int R, int G, int B) FieldBrightness { get; private set; } = (4096, 4096, 4096);

    /// <summary>Number of active multi-frame global hooks running.</summary>
    public int ActiveTimedHookCount => _timedHooks.Count;

    /// <summary>True while any finite blocking timed global hook is running (queried by <c>OpWait(-11)</c>).</summary>
    /// <remarks>
    /// The retail hooks that run in the hook-state pool (2034, 2036, 2071, 2074, 2075, 2097, 2111 and
    /// 2150) never gate the script: they are driven by the frame scheduler at <c>0x001848B0</c> and
    /// end on their own, so they are excluded here as they are the background visual effects.
    /// </remarks>
    public bool HasBlockingTimedHook => _timedHooks.Exists(t =>
        t.Kind is not (TimedHookKind.RepeatingSfx or TimedHookKind.BackgroundVisualEffect
            or TimedHookKind.RetailPersistentHook or TimedHookKind.DelayedEventTrigger)
        && !(t.Kind == TimedHookKind.ScreenFadeOverlay && t.Phase == 0));

    /// <summary>True while a scene tint or hook <c>2073</c> ambient fade is still interpolating (queried by <c>OpWait(-9)</c>).</summary>
    public bool HasActiveSceneTint => _sceneTintFramesRemaining > 0 || _timedHooks.Exists(t => t.Kind == TimedHookKind.SceneAmbientFade);

    /// <summary>Stage default fog/ambient color restored by hook <c>2170</c> (<c>0x00163FF0</c>).</summary>
    public (int Mode, int R, int G, int B, int Param) DefaultSceneAmbientColor { get; set; } = (0, 255, 255, 255, 0);

    /// <summary>
    /// Seeds the VM's default and active stage GS fog state from <c>STG/STGMAP.BIN</c> block 1 (<c>0x00163FF0</c>)
    /// so hooks <c>2073</c> and <c>2170</c> interpolate from and restore the slice's exact retail fog.
    /// </summary>
    public void ConfigureStageEnvironment(in Wild3StageEnvironment env)
    {
        var state = (env.HasFog ? 1 : 0, env.FogR, env.FogG, env.FogB, env.FogDivisor);
        DefaultSceneAmbientColor = state;
        SceneAmbientColor = state;
        _timedHooks.RemoveAll(t => t.Kind == TimedHookKind.SceneAmbientFade);
    }

    /// <summary>Directional light vector interpolated by hook <c>2027</c> (<c>0x001A6CE0</c>).</summary>
    public (float X, float Y, float Z) LightDirection { get; private set; } = (0f, -1f, 0f);

    /// <summary>Directional/field light RGB interpolated by hook <c>2028</c> (<c>0x001A6ED0</c>).</summary>
    public (int R, int G, int B) LightColor { get; private set; } = (4096, 4096, 4096);

    /// <summary>Active BGM/voice stream cue ID started by hook <c>2144</c> (<c>0x002AC3C0</c>), or -1.</summary>
    public int ActiveStreamCueId { get; private set; } = -1;

    /// <summary>True while stream cue started by hook <c>2144</c> is playing (cleared by hook <c>2145</c>).</summary>
    public bool StreamCueActive { get; private set; }

    /// <summary>Event script ID fired by delayed event launcher hook <c>2132</c> (<c>0x001B7E30</c>), or -1.</summary>
    public int PendingDelayedEventId { get; private set; } = -1;

    /// <summary>True when hook <c>2005</c> hides the field display.</summary>
    public bool FieldDisplayHidden { get; private set; }

    /// <summary>Most recent place-name picture ID set by hook <c>2048</c>, or -1.</summary>
    public int LastPlaceNamePicture { get; private set; } = -1;

    /// <summary>Most recent sky backdrop picture ID set by hook <c>2104</c>, or -1.</summary>
    public int LastSkyBackdropPicture { get; private set; } = -1;

    /// <summary>Clears <see cref="PendingDelayedEventId"/> once the host has dispatched the delayed event.</summary>
    public void ClearPendingDelayedEvent() => PendingDelayedEventId = -1;

    /// <summary>Returns trigger box halfword <paramref name="fieldIndex"/> (0..8) written by hook <c>2067</c> for <paramref name="actorId"/>.</summary>
    public short ActorTriggerBoxField(int actorId, int fieldIndex) =>
        actorId >= 0 && actorId < 128 && fieldIndex >= 0 && fieldIndex < 9 ? _actorTriggerBoxes[actorId, fieldIndex] : (short)0;

    /// <summary>Returns mesh render flags byte (bits 0..1) set by hook <c>2084</c> for <paramref name="actorId"/>.</summary>
    public byte ActorMeshFlags(int actorId) => actorId >= 0 && actorId < _actorMeshFlags.Length ? _actorMeshFlags[actorId] : (byte)0;

    /// <summary>Global stage status word queried into <c>V[0]</c> by hook <c>2176</c> (<c>0x001C3B80</c>).</summary>
    public int GlobalStageStatusWord { get; set; }

    /// <summary>Returns actor <c>+0x160</c> bit 1 set by hook <c>2165</c> for <paramref name="actorId"/>.</summary>
    public bool HasActorFlagBit1(int actorId) => actorId >= 0 && actorId < _actorFlagBit1.Length && _actorFlagBit1[actorId];

    /// <summary>Returns actor extra parameter <c>+0x0A</c> set by hook <c>2166</c> for <paramref name="actorId"/>.</summary>
    public short ActorExtraParam(int actorId) => actorId >= 0 && actorId < _actorExtraParam.Length ? _actorExtraParam[actorId] : (short)0;

    /// <summary>Returns slice texture UV scroll offset set by hook <c>2102</c> for <paramref name="textureSlot"/>.</summary>
    public (short U, short V) TextureUvOffset(int textureSlot) =>
        textureSlot >= 0 && textureSlot < _textureUvOffsets.Length ? _textureUvOffsets[textureSlot] : default;

    /// <summary>Records an actor's initial room spawn position restored by hook <c>2086</c> (<c>0x001B0F20</c>).</summary>
    public void SetActorInitialPosition(int actorId, float x, float y, float z)
    {
        if (actorId >= 0 && actorId < _actorInitialPositions.Length)
        {
            _actorInitialPositions[actorId] = (x, y, z);
            _actorHasInitialPosition[actorId] = true;
        }
    }

    /// <summary>Returns the current 12-bit RGB tint (4096 = 1.0) of <paramref name="actorId"/> (hooks <c>2030/2031/2033/2134/2135</c>).</summary>
    public (int R, int G, int B) ActorTint(int actorId) =>
        actorId >= 0 && actorId < _actorTints.Length ? _actorTints[actorId] : (4096, 4096, 4096);

    /// <summary>Returns the current opacity (0..255) of <paramref name="actorId"/> (hooks <c>2020/2062/2154</c>).</summary>
    public int ActorAlpha(int actorId) =>
        actorId >= 0 && actorId < _actorAlphas.Length ? _actorAlphas[actorId] : 255;

    /// <summary>Returns the current 12-bit scale (4096 = 1.0) of <paramref name="actorId"/> (hooks <c>2032/2085/2087</c>).</summary>
    public (int X, int Y, int Z) ActorScale(int actorId) =>
        actorId >= 0 && actorId < _actorScales.Length ? _actorScales[actorId] : (4096, 4096, 4096);

    /// <summary>Returns the current 3-axis Euler rotation in radians of <paramref name="actorId"/> (hooks <c>2019/2039</c>).</summary>
    public (float X, float Y, float Z) ActorEulerRad(int actorId) =>
        actorId >= 0 && actorId < _actorEulerRad.Length ? _actorEulerRad[actorId] : default;

    /// <summary>Returns flag halfword <paramref name="wordIndex"/> (0..3) of <paramref name="actorId"/> (hook <c>2157</c>).</summary>
    public short ActorFlagWord(int actorId, int wordIndex) =>
        actorId >= 0 && actorId < 128 && wordIndex >= 0 && wordIndex < 4 ? _actorFlagWords[actorId, wordIndex] : (short)0;

    /// <summary>Returns animation speed set by hook <c>2060</c> for <paramref name="actorId"/>.</summary>
    public int ActorAnimSpeed(int actorId) => actorId >= 0 && actorId < _actorAnimSpeeds.Length ? _actorAnimSpeeds[actorId] : 0;

    /// <summary>Returns animation frame set by hook <c>2060</c> for <paramref name="actorId"/>.</summary>
    public int ActorAnimFrame(int actorId) => actorId >= 0 && actorId < _actorAnimFrames.Length ? _actorAnimFrames[actorId] : 0;

    /// <summary>Returns actor <c>+0x160</c> bit 2 set by hook <c>2060</c> for <paramref name="actorId"/>.</summary>
    public bool HasActorFlagBit2(int actorId) => actorId >= 0 && actorId < _actorFlagBit2.Length && _actorFlagBit2[actorId];

    /// <summary>Returns party actor <c>+0x160</c> bit 1 set by hook <c>2158</c> for <paramref name="partySlot"/>.</summary>
    public bool HasPartyFlagBit1(int partySlot) => partySlot >= 0 && partySlot < _partyFlagBit1.Length && _partyFlagBit1[partySlot];

    /// <summary>Returns whether chest actor <paramref name="actorId"/> has been opened by hook <c>2019</c>.</summary>
    public bool IsChestOpened(int actorId) => actorId >= 0 && actorId < _actorChestOpened.Length && _actorChestOpened[actorId];

    /// <summary>Returns the current PS2 position recorded for <paramref name="actorId"/>.</summary>
    public (float X, float Y, float Z) ActorPosition(int actorId) =>
        actorId >= 0 && actorId < _actorPositions.Length ? _actorPositions[actorId] : default;

    /// <summary>Sets the current PS2 position recorded for <paramref name="actorId"/>.</summary>
    public void SetActorPosition(int actorId, float x, float y, float z)
    {
        if (actorId >= 0 && actorId < _actorPositions.Length) _actorPositions[actorId] = (x, y, z);
    }

    /// <summary>Returns whether actor <paramref name="actorId"/> has shadow/collision bit <c>0x4000</c> set (Hook <c>2148</c>, <c>0x001BBA30</c>).</summary>
    public bool HasActorShadowFlag(int actorId) =>
        actorId >= 0 && actorId < _actorShadowFlags.Length && _actorShadowFlags[actorId];

    /// <summary>Returns the most recent animation ID recorded for <paramref name="actorId"/> by <c>OpPlace</c>/<c>OpActorAnim</c> (queried by Hook 2093).</summary>
    public int ActorAnimationId(int actorId) => actorId >= 0 && actorId < _actorAnims.Length ? _actorAnims[actorId] : 0;

    /// <summary>Returns whether <paramref name="actorId"/> is currently marked active/visible (queried by Hook 2094).</summary>
    public bool IsActorVisible(int actorId) => actorId >= 0 && actorId < _actorVisible.Length && _actorVisible[actorId];

    /// <summary>Current dialogue window mode set by opcode <c>0x03</c>.</summary>
    public byte WindowMode => _windowMode;

    /// <summary>Current dialogue speaker ID set by opcode <c>0x03</c>, or -1 if closed.</summary>
    public short CurrentSpeakerId => _speakerId;

    /// <summary>Returns the most recent facing yaw recorded for <paramref name="actorId"/> by placement/stage hooks.</summary>
    public int ActorFacing(int actorId) => actorId >= 0 && actorId < _actorFacings.Length ? _actorFacings[actorId] : 0;

    /// <summary>Returns the most recent facial expression sequence set for <paramref name="actorId"/> by opcode <c>0x1D</c> (<c>0x00176A90</c>).</summary>
    public int ActorExpression(int actorId) => _actorExpressions.TryGetValue(actorId, out int seq) ? seq : 0;

    private static int ResolveHookActorSlot(int rawActorId) =>
        rawActorId == -1 ? 0
        : rawActorId <= -100 && rawActorId >= -103 ? (-100 - rawActorId)
        : rawActorId;

    /// <summary>Returns whether <paramref name="actorId"/> is currently moving (Hook <c>2173</c>, <c>SCUS_972.03 0x001C39B0</c>).</summary>
    public bool IsActorMoving(int actorId) => actorId >= 0 && actorId < _actorMoving.Length && _actorMoving[actorId];

    /// <summary>Sets runtime movement state for <paramref name="actorId"/> queried by Hook <c>2173</c>.</summary>
    public void SetActorMoving(int actorId, bool moving)
    {
        if (actorId >= 0 && actorId < _actorMoving.Length) _actorMoving[actorId] = moving;
    }

    /// <summary>Frame count requested by the most recent <c>0x0D</c> wait opcode (0 if not a timed wait).</summary>
    public int WaitFrames { get; private set; }

    /// <summary>Wait mode from the most recent <c>0x0D</c> wait opcode (0 for positive frame wait, negative for sync wait).</summary>
    public short WaitMode { get; private set; }

    /// <summary>Optional wait argument (e.g. target actor id for modes -2/-6, or frame count for mode -15).</summary>
    public short WaitArg { get; private set; }

    /// <summary>Most recent cutscene beat value written to variable 122.</summary>
    public int CutsceneBeat { get; private set; }

    /// <summary>True when the VM yielded on <c>0x06</c>/<c>0x07</c> waiting for the player to advance dialogue.</summary>
    public bool WaitingForMessage { get; private set; }

    /// <summary>Clears any pending wait state before resuming the machine.</summary>
    public void ClearWait()
    {
        WaitFrames = 0;
        WaitMode = 0;
        WaitArg = 0;
        WaitingForMessage = false;
    }

    /// <summary>Clears <see cref="PendingWarp"/> once the host has processed the stage/slice transition.</summary>
    public void ClearPendingWarp() => PendingWarp = null;

    /// <summary>The world this VM reads and writes, when it was built with one.</summary>
    /// <remarks>
    /// The script's own registers live in the world's shared block
    /// (<see cref="Wild3World.ScriptRegisters"/>), which is where retail's hook <c>2132</c> keeps the
    /// gate register it watches, so the world is part of the VM's public surface.
    /// </remarks>
    public Wild3World? World => _world;

    /// <summary>The current Gella balance accessible to event expressions (<c>0x21</c>).</summary>
    public int Gella
    {
        get => _world is not null ? _world.Gella : _localGella;
        set
        {
            int clamped = Math.Clamp(value, 0, MaxGella);
            if (_world is not null)
            {
                if (clamped > _world.Gella) _world.TotalGellaEarned += clamped - _world.Gella;
                _world.Gella = clamped;
            }
            else _localGella = clamped;
        }
    }

    /// <summary>The expression accumulator (<c>0x11</c>).</summary>
    public int Accumulator => _accumulator;

    public Wild3EventVm(Wild3World? world = null, int randomSeed = 0, Wild3Catalog? catalog = null, IReadOnlyList<Wild3ItemRecord>? itemRecords = null)
    {
        _world = world;
        _catalog = catalog;
        _itemRecords = itemRecords;
        _random = new Random(randomSeed);
        ResetActorVisualDefaults();
        RegisterOpcodes();
    }

    private void ResetActorVisualDefaults()
    {
        for (int i = 0; i < _actorTints.Length; i++) _actorTints[i] = (4096, 4096, 4096);
        Array.Fill(_actorAlphas, 255);
        for (int i = 0; i < _actorScales.Length; i++) _actorScales[i] = (4096, 4096, 4096);
    }

    /// <summary>Creates a <see cref="ScriptMachine"/> bound to this VM's opcode table and pre-fetch loop-wrap hook.</summary>
    public ScriptMachine Create(IWildArmsHost host, int variableCount = 512, int instructionBudget = 4096)
    {
        ScriptVariables registers = _world is { ScriptRegisters: { } shared } && shared.Count == variableCount
            ? shared
            : new ScriptVariables(variableCount);
        var machine = new ScriptMachine(host, registers, Opcodes, instructionBudget);
        machine.BeforeFetch = WrapLoopBeforeFetch;
        return machine;
    }

    /// <summary>Binds the active actor/trigger record's local flag slots (<c>Header[1] +0x00/+0x02</c>) for <c>0x14(-1)</c>/<c>0x14(-2)</c>.</summary>
    public void SetCurrentEventFlags(short flag0, short flag1)
    {
        _currentEventFlag0 = flag0;
        _currentEventFlag1 = flag1;
    }

    /// <summary>Resets transient execution stacks and starts <paramref name="eventIndex"/> in <paramref name="image"/>.</summary>
    public void Start(ScriptMachine machine, Wild3EventImage image, int eventIndex, string name, int triggerFlag = -1)
    {
        ResetExecutionState();
        _currentImage = image;
        _imageStringBuffers.Clear();
        CurrentEventIndex = eventIndex;
        CurrentEventActorId = eventIndex >= 0 && eventIndex < image.ActorDefinitions.Count ? (short)image.ActorDefinitions[eventIndex].ActorId : (short)-1;
        // SCUS_972.03 0x00177564..0x0017759C: clear V[122] (-19368(0x67)) and transient trigger flags 2000..2003 & 2006 before applying triggerFlag.
        if (machine.Variables.Count > EventStatusRegister)
            machine.Variables[EventStatusRegister] = 0;
        if (_world is not null)
        {
            if (EventTriggerFlagTalk < _world.ValueCount) _world[EventTriggerFlagTalk] = 0;
            if (EventTriggerFlagChest < _world.ValueCount) _world[EventTriggerFlagChest] = 0;
            if (EventTriggerFlagKeyItem < _world.ValueCount) _world[EventTriggerFlagKeyItem] = 0;
            if (EventTriggerFlagFieldTool < _world.ValueCount) _world[EventTriggerFlagFieldTool] = 0;
            if (EventTriggerFlagSpecial < _world.ValueCount) _world[EventTriggerFlagSpecial] = 0;
        }
        int effectiveTriggerFlag = triggerFlag;
        if (eventIndex >= 0 && eventIndex < image.ActorDefinitions.Count)
        {
            Wild3StageActorDef def = image.ActorDefinitions[eventIndex];
            _currentEventFlag0 = def.Flag0;
            _currentEventFlag1 = def.Flag1;
            if (triggerFlag == EventTriggerFlagKeyItem)
            {
                // SCUS_972.03 0x002255F0..0x00225660: Key Item (e.g. Duplicator #26) on a ContactFlags & 0x20 chest
                // sets Flag[2002]=1 (leaving Flag[2001]=0) and populates V[126] (item/gella) & V[7] (stack count).
                if ((def.ContactFlags & 0x0020) != 0)
                {
                    if (machine.Variables.Count > 126)
                        machine.Variables[126] = def.ChestPayload < 0 ? def.ChestPayload : (def.ChestPayload & 0xFF);
                    if (machine.Variables.Count > 7 && def.ChestPayload >= 0)
                        machine.Variables[7] = def.ChestPayload >> 8;
                }
            }
            else if (def.IsChest && (triggerFlag < 0 || triggerFlag == EventTriggerFlagTalk || triggerFlag == EventTriggerFlagChest))
            {
                // SCUS_972.03 0x00178458..0x001784CC: Normal chest interaction (ContactFlags & 0x20 or Flags & 0x80)
                // upgrades triggerFlag to 2001 and populates V[126] (item ID or negative Gella) and V[3] (stack count).
                effectiveTriggerFlag = EventTriggerFlagChest;
                if (machine.Variables.Count > 126)
                    machine.Variables[126] = def.ChestPayload < 0 ? def.ChestPayload : (def.ChestPayload & 0xFF);
                if (machine.Variables.Count > 3 && def.ChestPayload >= 0)
                    machine.Variables[3] = def.ChestPayload >> 8;
            }
        }
        if (_world is not null && effectiveTriggerFlag >= 0 && effectiveTriggerFlag < _world.ValueCount)
            _world[effectiveTriggerFlag] = 1;
        machine.BeforeFetch = WrapLoopBeforeFetch;
        ScriptProgram program = image.ToEventProgram(name);
        if (eventIndex < 0 || eventIndex >= program.Entries.Count)
            throw new ArgumentOutOfRangeException(nameof(eventIndex), $"Event image {name} has {program.Entries.Count} entries; index {eventIndex} is out of range.");
        machine.Start(program, program.Entries[eventIndex]);
    }

    /// <summary>Clears transient execution stacks (loops, argument frames, pending warp).</summary>
    public void ResetExecutionState()
    {
        _loops.Clear();
        _loopWraps = 0;
        _args.Clear();
        _argFrames.Clear();
        _speakerId = -1;
        _windowMode = 0;
        PendingWarp = null;
        PendingPreloadStageModule = -1;
        PendingPreloadMapSlice = -1;
        ActiveFieldToolsCleared = false;
        ActiveFade = null;
        _placedActors.Clear();
        LastStageHook = -1;
        LastCamera = null;
        ExecutedInstructions = 0;
        _trace.Clear();
        _previousBgmId = -1;
        CurrentBgmId = -1;
        CurrentWindow = null;
        LastActorAnimation = null;
        LastSceneTint = null;
        LastStageFog = null;
        ActiveScreenOverlay = null;
        LastScriptEffect = null;
        LastSubsystem = -1;
        LastPartyRoster = null;
        LastScriptBattleAction = -1;
        LastScriptActionCaster = -1;
        LastScriptActionTargetCount = 0;
        MaxCallDepth = 0;
        Array.Clear(_actorFacings);
        _actorExpressions.Clear();
        Array.Clear(_actorAnims);
        Array.Clear(_actorVisible);
        Array.Clear(_actorMoving);
        Array.Clear(_actorPositions);
        Array.Clear(_actorInitialPositions);
        Array.Clear(_actorHasInitialPosition);
        Array.Clear(_actorInitialFacings);
        Array.Clear(_actorEulerRad);
        Array.Clear(_actorFlagWords);
        Array.Clear(_actorAnimSpeeds);
        Array.Clear(_actorAnimFrames);
        Array.Clear(_actorFlagBit2);
        Array.Clear(_partyFlagBit1);
        Array.Clear(_actorChestOpened);
        Array.Clear(_actorShadowFlags);
        ResetActorVisualDefaults();
        _timedHooks.Clear();
        _retailHookSlots.Clear();
        _sceneTintFramesRemaining = 0;
        LastRequestedMovieId = -1;
        ScriptMovieActive = false;
        CutsceneLockFlag = false;
        EventPauseFlag = false;
        StageMotionParam = 0;
        BattleStageParam = 1;
        CameraSnapRequested = false;
        CameraEye = default;
        CameraTarget = default;
        CameraFocusActor = -1;
        SavedReturnPoint = default;
        ActiveCameraEye = default;
        SavedCameraEye = default;
        SavedCameraTarget = default;
        HasSavedCamera = false;
        CameraRotationRad = default;
        CameraFovDegrees = 45f;
        CameraFocalLength = DefaultCameraFocalLength;
        CameraShakeFrames = 0;
        CameraShakeIntensity = 0f;
        Array.Clear(_actorTriggerBoxes);
        Array.Clear(_actorMeshFlags);
        Array.Clear(_textureUvOffsets);
        Array.Clear(_puzzleMonitorActors);
        Array.Clear(_actorFlagBit1);
        Array.Clear(_actorExtraParam);
        SceneAmbientColor = DefaultSceneAmbientColor;
        LightDirection = (0f, -1f, 0f);
        LightColor = (4096, 4096, 4096);
        ActiveStreamCueId = -1;
        StreamCueActive = false;
        PendingDelayedEventId = -1;
        FieldDisplayHidden = false;
        LastPlaceNamePicture = -1;
        LastSkyBackdropPicture = -1;
        FieldBrightness = (4096, 4096, 4096);
        LastEffectOrBattle = -1;
        WaitFrames = 0;
        WaitMode = 0;
        WaitArg = 0;
        CutsceneBeat = 0;
        WaitingForMessage = false;
        _currentEventFlag0 = -1;
        _currentEventFlag1 = -1;
        CurrentEventIndex = -1;
        CurrentEventActorId = -1;
        _accumulator = 0;
    }

    private static readonly HashSet<int> ImplementedGlobalHookSet = [2001, 2002, 2003, 2004, 2005, 2006, 2007, 2008, 2009, 2010, 2011, 2012, 2013, 2014, 2015, 2016, 2017, 2018, 2019, 2020, 2021, 2022, 2023, 2024, 2025, 2026, 2027, 2028, 2029, 2030, 2031, 2032, 2033, 2034, 2035, 2036, 2037, 2038, 2039, 2040, 2041, 2042, 2043, 2044, 2045, 2046, 2047, 2048, 2049, 2050, 2051, 2052, 2053, 2054, 2055, 2056, 2057, 2058, 2059, 2060, 2061, 2062, 2063, 2064, 2065, 2066, 2067, 2068, 2069, 2070, 2071, 2072, 2073, 2074, 2075, 2076, 2077, 2078, 2079, 2080, 2081, 2082, 2083, 2084, 2085, 2086, 2087, 2088, 2089, 2090, 2091, 2092, 2093, 2094, 2095, 2096, 2097, 2098, 2099, 2100, 2101, 2102, 2103, 2104, 2105, 2106, 2107, 2108, 2109, 2110, 2111, 2112, 2113, 2114, 2115, 2116, 2117, 2118, 2119, 2120, 2121, 2122, 2123, 2124, 2125, 2126, 2127, 2128, 2129, 2130, 2131, 2132, 2133, 2134, 2135, 2136, 2137, 2138, 2139, 2140, 2141, 2142, 2143, 2144, 2145, 2146, 2147, 2148, 2149, 2150, 2151, 2152, 2153, 2154, 2155, 2156, 2157, 2158, 2159, 2160, 2161, 2162, 2163, 2164, 2165, 2166, 2167, 2168, 2169, 2170, 2171, 2172, 2173, 2174, 2175, 2176, 2177];

    /// <summary>Returns true when global stage hook <paramref name="hookId"/> (&gt;= 2000) is implemented in <see cref="Wild3EventVm"/>.</summary>
    public static bool IsGlobalHookImplemented(int hookId) => ImplementedGlobalHookSet.Contains(hookId);

    /// <summary>Collects all distinct <c>0x0E</c> stage-module hook IDs referenced across every reachable entry in <paramref name="eventData"/>.</summary>
    public IReadOnlyList<ushort> CollectStageHooks(Wild3EventData eventData)
    {
        var hooks = new HashSet<ushort>();
        for (int index = 0; index < eventData.Images.Count; index++)
        {
            Wild3EventImage image = eventData.ImageAt(index);
            if (image.EventEntries.Count == 0) continue;
            ScriptProgram prog = image.ToEventProgram($"stage_{index:D2}");
            ReadOnlySpan<byte> code = prog.Code.Span;
            var visited = new HashSet<int>();
            var queue = new Queue<int>();
            foreach (int entry in prog.Entries) if (visited.Add(entry)) queue.Enqueue(entry);
            while (queue.Count > 0)
            {
                int pc = queue.Dequeue();
                if (pc < 0 || pc >= code.Length) continue;
                byte op = code[pc];
                ScriptOperandLayout? layout = Opcodes.LayoutOf(op);
                int opLen = layout?.LengthOf(code[(pc + 1)..]) ?? 0;
                if (opLen < 0 || pc + 1 + opLen > code.Length) continue;
                if (op == 0x0E && opLen == 2)
                    hooks.Add(BinaryPrimitives.ReadUInt16LittleEndian(code.Slice(pc + 1, 2)));
                foreach (uint target in ExtractBranchTargets(op, code.Slice(pc + 1, opLen), prog.Origin))
                    if (target >= prog.Origin && target - prog.Origin < (uint)code.Length)
                    {
                        int rel = (int)(target - prog.Origin);
                        if (visited.Add(rel)) queue.Enqueue(rel);
                    }
                int next = pc + 1 + opLen;
                if (!StopsFallThrough(op) && next < code.Length && visited.Add(next)) queue.Enqueue(next);
            }
        }
        var sorted = new List<ushort>(hooks);
        sorted.Sort();
        return sorted;
    }

    /// <summary>
    /// Walks reachable instructions of <paramref name="entryIndex"/> in <paramref name="image"/> using this VM's exact
    /// opcode layouts and branch targets to decode its retail <c>Op 0x10</c> (<see cref="Wild3EventWarp"/>) or
    /// <c>Op 0x1C</c> battle encounter (<c>mode == 1</c>).
    /// </summary>
    public Wild3OverworldEntryTarget InspectEntryTarget(Wild3EventImage image, int entryIndex)
    {
        if (entryIndex < 0 || entryIndex >= image.EventEntries.Count)
            return new Wild3OverworldEntryTarget(entryIndex, null);
        ScriptProgram prog = image.ToEventProgram("stage_inspect");
        ReadOnlySpan<byte> code = prog.Code.Span;
        int start = prog.Entries[entryIndex];
        if (start < 0 || start >= code.Length)
            return new Wild3OverworldEntryTarget(entryIndex, null);
        var visited = new HashSet<int> { start };
        var queue = new Queue<int>();
        queue.Enqueue(start);
        Wild3EventWarp? firstWarp = null;
        int battleFormation = -1, battleArena = -1;
        while (queue.Count > 0)
        {
            int pc = queue.Dequeue();
            if (pc < 0 || pc >= code.Length) continue;
            byte op = code[pc];
            ScriptOperandLayout? layout = Opcodes.LayoutOf(op);
            int opLen = layout?.LengthOf(code[(pc + 1)..]) ?? 0;
            if (opLen < 0 || pc + 1 + opLen > code.Length) continue;
            if (op == 0x10 && opLen == 12 && firstWarp is null)
            {
                ReadOnlySpan<byte> args = code.Slice(pc + 1, 12);
                short stageMod = BinaryPrimitives.ReadInt16LittleEndian(args[0..2]);
                short mapSlice = BinaryPrimitives.ReadInt16LittleEndian(args[2..4]);
                short x = BinaryPrimitives.ReadInt16LittleEndian(args[4..6]);
                short y = BinaryPrimitives.ReadInt16LittleEndian(args[6..8]);
                short z = BinaryPrimitives.ReadInt16LittleEndian(args[8..10]);
                short rot = BinaryPrimitives.ReadInt16LittleEndian(args[10..12]);
                if (stageMod > 0 && stageMod < 78)
                    firstWarp = new Wild3EventWarp(stageMod, mapSlice, x, y, z, rot);
            }
            else if (op == 0x1C && opLen == 5 && battleFormation < 0)
            {
                ReadOnlySpan<byte> args = code.Slice(pc + 1, 5);
                short id = BinaryPrimitives.ReadInt16LittleEndian(args[0..2]);
                short arena = BinaryPrimitives.ReadInt16LittleEndian(args[2..4]);
                byte mode = args[4];
                if (mode == 1 && id > 0 && id < 1000)
                {
                    battleFormation = id;
                    battleArena = arena;
                }
            }
            foreach (uint target in ExtractBranchTargets(op, code.Slice(pc + 1, opLen), prog.Origin))
                if (target >= prog.Origin && target - prog.Origin < (uint)code.Length)
                {
                    int rel = (int)(target - prog.Origin);
                    if (visited.Add(rel)) queue.Enqueue(rel);
                }
            int next = pc + 1 + opLen;
            if (!StopsFallThrough(op) && next < code.Length && visited.Add(next)) queue.Enqueue(next);
        }
        return new Wild3OverworldEntryTarget(entryIndex, firstWarp, battleFormation, battleArena);
    }

    public ScriptOpcodeScan ScanAll(Wild3EventData eventData)
    {
        var programs = new List<ScriptProgram>(eventData.Images.Count);
        for (int index = 0; index < eventData.Images.Count; index++)
        {
            Wild3EventImage image = eventData.ImageAt(index);
            if (image.EventEntries.Count == 0) continue;
            programs.Add(image.ToEventProgram($"stage_{index:D2}"));
        }
        return Opcodes.ScanReachable(programs, ExtractBranchTargets, StopsFallThrough);
    }

    private void RegisterOpcodes()
    {
        Opcodes.Register(0x00, "ret", ScriptOperandLayout.None, OpReturn);
        Opcodes.Register(0x01, "call", LayoutFixed(3), OpCall);
        Opcodes.Register(0x02, "exit", ScriptOperandLayout.None, OpExit);
        Opcodes.Register(0x03, "win_open", ScriptOperandLayout.Measured(MeasureWinOpen), OpWinOpen);
        Opcodes.Register(0x04, "win_close", ScriptOperandLayout.None, OpWinClose);
        Opcodes.Register(0x05, "win_close_wait", ScriptOperandLayout.None, OpWinCloseWait);
        Opcodes.Register(0x06, "text", ScriptOperandLayout.Measured(MeasureText), OpText);
        Opcodes.Register(0x07, "text_wait", ScriptOperandLayout.Measured(MeasureText), OpTextWait);
        Opcodes.Register(0x08, "assign", ScriptOperandLayout.Measured(MeasureAssign), OpAssign);
        Opcodes.Register(0x09, "jmp", LayoutFixed(3), OpJump);
        Opcodes.Register(0x0A, "break", LayoutFixed(3), OpBreak);
        Opcodes.Register(0x0B, "jz", ScriptOperandLayout.Measured(MeasureBranchExpr), OpBranchIfFalse);
        Opcodes.Register(0x0C, "while", ScriptOperandLayout.Measured(MeasureBranchExpr), OpWhile);
        Opcodes.Register(0x0D, "wait", ScriptOperandLayout.Measured(MeasureWait), OpWait);
        Opcodes.Register(0x0E, "stage_hook", LayoutFixed(2), OpStageHook);
        Opcodes.Register(0x0F, "fade", ScriptOperandLayout.Measured(MeasureFade), OpFade);
        Opcodes.Register(0x10, "warp", LayoutFixed(12), OpWarp);
        Opcodes.Register(0x11, "place", LayoutFixed(16), OpPlace);
        Opcodes.Register(0x12, "push_arg", ScriptOperandLayout.Measured(MeasureExprRead), OpPushArg);
        Opcodes.Register(0x13, "args_begin", ScriptOperandLayout.None, OpArgsBegin);
        Opcodes.Register(0x14, "args_end", ScriptOperandLayout.None, OpArgsEnd);
        Opcodes.Register(0x15, "act_anim", LayoutFixed(6), OpActorAnim);
        Opcodes.Register(0x16, "scene_tint", LayoutFixed(14), OpSceneTint);
        Opcodes.Register(0x17, "act_show", LayoutFixed(2), OpActorShow);
        Opcodes.Register(0x18, "act_hide", LayoutFixed(2), OpActorHide);
        Opcodes.Register(0x19, "act_path", ScriptOperandLayout.Measured(MeasureActorPath), OpActorPath);
        Opcodes.Register(0x1A, "sfx", LayoutFixed(3), OpPlaySfx);
        Opcodes.Register(0x1B, "bgm", LayoutFixed(3), OpPlayBgm);
        Opcodes.Register(0x1C, "effect_battle", LayoutFixed(5), OpEffectBattle);
        Opcodes.Register(0x1D, "act_face", LayoutFixed(4), OpActorFace);
        Opcodes.Register(0x1E, "screen_overlay", LayoutFixed(10), OpScreenOverlay);
        Opcodes.Register(0x1F, "scene_tint_move", LayoutFixed(14), OpSceneTint);
        Opcodes.Register(0x20, "act_look", LayoutFixed(4), OpActorLook);
        Opcodes.Register(0x21, "subsys", ScriptOperandLayout.None, OpSubsystem);
        Opcodes.Register(0x22, "battle_formation", LayoutFixed(2), OpBattleFormation);
        Opcodes.Register(0x23, "party_roster", LayoutFixed(10), OpPartyRoster);
    }

    private static ScriptOperandLayout LayoutFixed(int bytes) =>
        ScriptOperandLayout.Measured(span => span.Length >= bytes ? bytes : -1);

    private static bool StopsFallThrough(byte opcode) => opcode is 0x00 or 0x02 or 0x09 or 0x0A;

    private static IReadOnlyList<uint> ExtractBranchTargets(byte opcode, ReadOnlySpan<byte> operands, uint origin)
    {
        switch (opcode)
        {
            case 0x01:
            case 0x09:
            case 0x0A:
            {
                if (operands.Length < 3) return [];
                uint target = ReadUInt24(operands);
                return target == NoOpCallTarget ? [] : [target];
            }
            case 0x0B:
            case 0x0C:
            {
                int exprLen = MeasureExprRead(operands);
                if (exprLen < 0 || exprLen + 3 > operands.Length) return [];
                return [ReadUInt24(operands[exprLen..])];
            }
            default:
                return [];
        }
    }

    private static uint ReadUInt24(ReadOnlySpan<byte> bytes) =>
        (uint)(bytes[0] | (bytes[1] << 8) | (bytes[2] << 16));

    // ---- Operand length measurement (matching SCUS_972.03 exact byte consumption) ----

    private static int MeasureWinOpen(ReadOnlySpan<byte> operands)
    {
        if (operands.Length < 3) return -1;
        int total = operands[0] switch
        {
            3 => 13,
            4 => 9,
            _ => 3,
        };
        return total <= operands.Length ? total : -1;
    }

    private static int MeasureText(ReadOnlySpan<byte> operands)
    {
        int at = 0;
        while (at < operands.Length)
        {
            byte b = operands[at];
            if (b is 0x00 or 0xFD or 0xFE or 0xFF) return at + 1;
            if ((b >= 0x81 && b <= 0x9F) || (b >= 0xE0 && b <= 0xFC))
                at += 2;
            else
                at += 1;
        }
        return -1;
    }

    private static int MeasureAssign(ReadOnlySpan<byte> operands)
    {
        int rhs = MeasureExprRead(operands);
        if (rhs < 0) return -1;
        int lhs = MeasureExprWrite(operands[rhs..]);
        return lhs < 0 ? -1 : rhs + lhs;
    }

    private static int MeasureBranchExpr(ReadOnlySpan<byte> operands)
    {
        int expr = MeasureExprRead(operands);
        if (expr < 0 || expr + 3 > operands.Length) return -1;
        return expr + 3;
    }

    private static int MeasureWait(ReadOnlySpan<byte> operands)
    {
        if (operands.Length < 2) return -1;
        short mode = BinaryPrimitives.ReadInt16LittleEndian(operands);
        int total = mode is -6 or -8 or -7 or -14 or -13 or -15 or -2 ? 4 : 2;
        return total <= operands.Length ? total : -1;
    }

    private static int MeasureFade(ReadOnlySpan<byte> operands)
    {
        if (operands.Length < 1) return -1;
        int total = (sbyte)operands[0] == -1 ? 9 : 1;
        return total <= operands.Length ? total : -1;
    }

    private static int MeasureActorPath(ReadOnlySpan<byte> operands)
    {
        if (operands.Length < 2) return -1;
        int at = 2;
        while (at + 2 <= operands.Length)
        {
            short cmd = BinaryPrimitives.ReadInt16LittleEndian(operands[at..]);
            if (cmd is -1 or -2) return at + 2;
            int step = cmd switch
            {
                -11 or -13 or -17 or -19 or -20 or -21 or -22 => 4,
                -12 or -15 or -18 => 10,
                -14 => 2,
                -10 => -1,
                _ => 8,
            };
            if (step < 0 || at + step > operands.Length) return -1;
            at += step;
        }
        return -1;
    }

    private static int MeasureExprRead(ReadOnlySpan<byte> operands)
    {
        if (operands.Length < 1) return -1;
        byte tag = operands[0];
        if (tag <= 0x08 || (tag >= 0x0A && tag <= 0x0E))
        {
            int a = MeasureExprRead(operands[1..]);
            if (a < 0) return -1;
            int b = MeasureExprRead(operands[(1 + a)..]);
            return b < 0 ? -1 : 1 + a + b;
        }
        if (tag is 0x09 or 0x12 or 0x13 or 0x14 or 0x22 or 0x26)
        {
            int a = MeasureExprRead(operands[1..]);
            return a < 0 ? -1 : 1 + a;
        }
        return tag switch
        {
            0x10 => operands.Length >= 3 ? 3 : -1,
            0x11 or 0x21 or 0x2A => 1,
            0x15 => operands.Length >= 4 ? 4 : -1,
            0x16 => operands.Length >= 2 ? 2 : -1,
            _ => -1,
        };
    }

    private static int MeasureExprWrite(ReadOnlySpan<byte> operands)
    {
        if (operands.Length < 1) return -1;
        byte tag = operands[0];
        if (tag is 0x13 or 0x14 or 0x22 or 0x26 or 0x2A)
        {
            int a = MeasureExprRead(operands[1..]);
            return a < 0 ? -1 : 1 + a;
        }
        return tag switch
        {
            0x11 or 0x21 => 1,
            0x16 => operands.Length >= 2 ? 2 : -1,
            _ => -1,
        };
    }

    /// <summary>The text code that asks a question (<c>&lt;13&gt;N</c>).</summary>
    public const byte ChoiceTag = 0x13;

    /// <summary>The answers a question code offers: N listed answers, or Yes and No for code 9.</summary>
    public static int ChoiceAnswers(int choice) => choice == 9 ? 2 : choice;

    /// <summary>
    /// Gives the answer to the question the waiting text asked: the script reads it as the accumulator, the first
    /// answer as 0 (the library's bookshelf reads its book when <c>accumulator == 0</c>, the Yes).
    /// </summary>
    public void AnswerChoice(int answer) => _accumulator = answer;

    /// <summary>Writes <paramref name="value"/> to the VM expression accumulator (<c>0x11</c>).</summary>
    public void SetAccumulator(int value) => _accumulator = value;

    /// <summary>Updates actor <paramref name="actorId"/>'s animation/state halfword (<c>+0xC8</c>) in VM state.</summary>
    public void SetActorAnimState(int actorId, int state)
    {
        if (actorId >= 0 && actorId < _actorAnims.Length) _actorAnims[actorId] = state;
    }

    /// <summary>Updates <see cref="EventPauseFlag"/> (<c>0x664578</c>) from stage-local hooks (e.g. <c>d15:16</c>, <c>d32:21</c>).</summary>
    public void SetEventPauseFlag(bool paused) => EventPauseFlag = paused;

    /// <summary>Updates the saved return spawn point (<c>0x668DA4..0x668DB0</c>, used by global hook <c>2141</c> and <c>d37.bin</c> hook <c>16</c>).</summary>
    public void SetSavedReturnPoint(float x, float y, float z, float angleRad) => SavedReturnPoint = (x, y, z, angleRad);

    /// <summary>
    /// Compares two null-terminated byte strings in the active stage event image at PS2 virtual addresses
    /// <paramref name="addrA"/> and <paramref name="addrB"/>, matching <c>SCUS_972.03 0x284DE8</c> (<c>strcmp</c>, used by <c>d33.bin</c> hook 20).
    /// </summary>
    private readonly Dictionary<int, string> _imageStringBuffers = new();

    /// <summary>Reads a NUL-terminated ASCII/Latin-1 string from the active stage event image at <paramref name="addr"/>, honoring runtime buffers written by <c>OpSubsystem 0</c> (<c>V[1]=3</c>).</summary>
    public string ReadImageString(int addr)
    {
        if (_imageStringBuffers.TryGetValue(addr, out string? buffered)) return buffered;
        if (_currentImage is null) return "";
        ReadOnlySpan<byte> bytes = _currentImage.EventBytes.Span;
        int off = addr - (int)Wild3EventImage.AddressBase;
        if (off < 0 || off >= bytes.Length) return "";
        int end = off;
        while (end < bytes.Length && end - off < 256 && bytes[end] != 0) end++;
        return Encoding.Latin1.GetString(bytes.Slice(off, end - off));
    }

    /// <summary>Writes a runtime string into the stage event image buffer at <paramref name="addr"/> (matching <c>SCUS_972.03 0x002296B8</c> password writeback).</summary>
    public void WriteImageString(int addr, string value)
    {
        _imageStringBuffers[addr] = value ?? "";
    }

    public int CompareImageStrings(int addrA, int addrB)
    {
        if (_imageStringBuffers.ContainsKey(addrA) || _imageStringBuffers.ContainsKey(addrB))
            return string.CompareOrdinal(ReadImageString(addrA), ReadImageString(addrB));
        if (_currentImage is null) return addrA.CompareTo(addrB);
        ReadOnlySpan<byte> bytes = _currentImage.EventBytes.Span;
        int offA = addrA - (int)Wild3EventImage.AddressBase;
        int offB = addrB - (int)Wild3EventImage.AddressBase;
        if (offA < 0 || offA >= bytes.Length || offB < 0 || offB >= bytes.Length)
            return addrA.CompareTo(addrB);
        for (int i = 0; i < 256 && offA + i < bytes.Length && offB + i < bytes.Length; i++)
        {
            byte a = bytes[offA + i];
            byte b = bytes[offB + i];
            if (a != b) return a - b;
            if (a == 0) return 0;
        }
        return 0;
    }

    // ---- Expression evaluation (matching SCUS_972.03 0x171C10 / 0x171C40) ----

    private int EvalExpr(ScriptContext context)
    {
        byte tag = context.Reader.ReadByte();
        switch (tag)
        {
            // Binary operators: retail evaluates RHS first, then LHS.
            case 0x00: { int r = EvalExpr(context); int l = EvalExpr(context); return l == r ? 1 : 0; }
            case 0x01: { int r = EvalExpr(context); int l = EvalExpr(context); return l != r ? 1 : 0; }
            case 0x02: { int r = EvalExpr(context); int l = EvalExpr(context); return l > r ? 1 : 0; }
            case 0x03: { int r = EvalExpr(context); int l = EvalExpr(context); return l >= r ? 1 : 0; }
            case 0x04: { int r = EvalExpr(context); int l = EvalExpr(context); return l < r ? 1 : 0; }
            case 0x05: { int r = EvalExpr(context); int l = EvalExpr(context); return l <= r ? 1 : 0; }
            case 0x06: { int r = EvalExpr(context); int l = EvalExpr(context); return l & r; }
            case 0x07: { int r = EvalExpr(context); int l = EvalExpr(context); return l | r; }
            case 0x08: { int r = EvalExpr(context); int l = EvalExpr(context); return l ^ r; }
            case 0x09: return EvalExpr(context) == 0 ? 1 : 0;
            case 0x0A: { int r = EvalExpr(context); int l = EvalExpr(context); return l + r; }
            case 0x0B: { int r = EvalExpr(context); int l = EvalExpr(context); return l - r; }
            case 0x0C: { int r = EvalExpr(context); int l = EvalExpr(context); return l * r; }
            case 0x0D: { int r = EvalExpr(context); int l = EvalExpr(context); return r == 0 ? 0 : (l == int.MinValue && r == -1 ? int.MinValue : l / r); }
            case 0x0E: { int r = EvalExpr(context); int l = EvalExpr(context); return r == 0 || (l == int.MinValue && r == -1) ? 0 : l % r; }
            case 0x10: return context.Reader.ReadInt16();
            case 0x11: return _accumulator;
            case 0x12:
            {
                int bound = EvalExpr(context);
                return bound <= 0 ? 0 : _random.Next(bound);
            }
            case 0x13:
            {
                int index = NormalizeVariableIndex(EvalExpr(context), context.Variables.Count);
                return index >= 0 ? context.Variables[index] : 0;
            }
            case 0x14:
            {
                int flag = ResolveFlagIndex(EvalExpr(context));
                if (flag < 0 || flag >= Wild3World.RetailFlagCount) return 0;
                return context.Host.GetGameValue(flag) != 0 ? 1 : 0;
            }
            case 0x15: return (int)context.Reader.ReadUInt24();
            case 0x16:
            {
                int slot = CurrentArgBase() + context.Reader.ReadByte();
                return slot >= 0 && slot < _args.Count ? _args[slot] : 0;
            }
            case 0x21: return Gella;
            // retail 0x172010: arg 0 returns active leader Drifter ID (0x6648B0), arg 1 returns Inn stay cost (sum(Lv*5) with 0x18CF00 discount)
            case 0x22:
            {
                int query = EvalExpr(context);
                return query switch
                {
                    0 => _world?.ActiveLeaderDrifterId ?? 0,
                    1 => _world?.RetailInnCost() ?? 0,
                    _ => 0,
                };
            }
            // retail 0x172280 -> 0x1720E0(itemId, 0): returns 1 if party holds at least 1 of itemId, else 0
            case 0x26:
            {
                int item = EvalExpr(context);
                return RetailInventoryOp(item, 0);
            }
            // retail's reader for 0x2A (0x172300) returns 0 and reads nothing more
            case 0x2A: return 0;
            default:
                throw new ScriptFaultException(Name, context.Program.Name, tag, $"expr 0x{tag:X2}",
                    context.Reader.Address, context.Reader.Offset, []);
        }
    }

    private int AssignExpr(ScriptContext context, int value)
    {
        byte tag = context.Reader.ReadByte();
        switch (tag)
        {
            case 0x11:
                _accumulator = value;
                return value;
            case 0x13:
            {
                int index = NormalizeVariableIndex(EvalExpr(context), context.Variables.Count);
                if (index >= 0)
                {
                    context.Variables[index] = value;
                    if (index == 122)
                    {
                        CutsceneBeat = value;
                        context.Host.SetCutsceneBeat(value);
                    }
                }
                return value;
            }
            case 0x14:
            {
                int flag = ResolveFlagIndex(EvalExpr(context));
                if (flag >= 0 && flag < Wild3World.RetailFlagCount)
                    context.Host.SetGameValue(flag, value != 0 ? 1 : 0);
                return value;
            }
            case 0x16:
            {
                int slot = CurrentArgBase() + context.Reader.ReadByte();
                while (_args.Count <= slot) _args.Add(0);
                _args[slot] = value;
                return value;
            }
            case 0x21:
                // retail 0x171FD0..0x172000: clamps Gella at 9,999,999 and returns 1 when clamped, else 0
                Gella = value;
                return value > MaxGella ? 1 : 0;
            case 0x22:
                // retail 0x1720C0: evaluates operand and returns 0 (no-op write)
                EvalExpr(context);
                return 0;
            case 0x26:
            {
                // retail 0x1722B0 -> 0x1720E0(itemId=value, op=arg==-1 ? +1 : arg):
                // arg==-1 (or >0) adds +1 item (0 on success, -1 if at 99 cap); arg<0 (e.g. -2) removes 1 item (0 or -1)
                int op = EvalExpr(context);
                return RetailInventoryOp(value, op == -1 ? 1 : op);
            }
            case 0x2A:
            {
                // retail's writer (0x172310) reads one operand it does not use, hands tool `value` over, and returns 0
                EvalExpr(context);
                _world?.GiveTool(value);
                return 0;
            }
            default:
                throw new ScriptFaultException(Name, context.Program.Name, tag, $"lvalue 0x{tag:X2}",
                    context.Reader.Address, context.Reader.Offset, []);
        }
    }

    private int ResolveFlagIndex(int flag) => flag switch
    {
        -1 => _currentEventFlag0,
        -2 => _currentEventFlag1,
        _ => flag,
    };

    private int RetailInventoryOp(int itemId, int op)
    {
        if (itemId < 0 || itemId >= Wild3Catalog.ItemCount) return op == 0 ? 0 : -1;
        int current = _world is not null ? _world.GetItemCount(itemId) : _localItems[itemId];
        if (op == 0) return current > 0 ? 1 : 0;
        if (op > 0)
        {
            if (current >= 99) return -1;
            int next = current + 1;
            if (_world is not null) _world.SetItemCount(itemId, next);
            else _localItems[itemId] = next;
            return 0;
        }
        if (current <= 0) return -1;
        int dec = current - 1;
        if (_world is not null) _world.SetItemCount(itemId, dec);
        else _localItems[itemId] = dec;
        return 0;
    }

    private int CurrentArgBase() => _argFrames.Count > 0 ? _argFrames[^1] : 0;

    private static int NormalizeVariableIndex(int raw, int count)
    {
        if (raw < -199) raw += 319;
        return raw >= 0 && raw < count ? raw : -1;
    }

    private static int AddressToOffset(ScriptProgram program, uint address) =>
        (int)(address - program.Origin);

    /// <summary>Matches retail <c>0x178688</c>: before every opcode fetch, wrap back to the active <c>0x0C</c> loop header when PC reaches its end offset.</summary>
    private int WrapLoopBeforeFetch(int pc)
    {
        ExecutedInstructions++;
        if (EnableTrace) _trace.Add(pc);
        while (_loops.Count > 0 && pc == _loops[^1].EndOffset)
        {
            if (++_loopWraps > 4096)
            {
                _loops.Clear();
                break;
            }
            pc = _loops[^1].StartOffset;
        }
        return pc;
    }

    // ---- Opcode handlers ----

    private void OpReturn(ScriptContext context)
    {
        bool topLevel = context.Machine.Depth == 0;
        context.Return();
        if (topLevel)
        {
            // SCUS_972.03 0x00173078..0x00173084: top-level event completion clears post-battle flags 2008 and 2009.
            context.Host.SetGameValue(Wild3World.BattleReturnedFlag, 0);
            context.Host.SetGameValue(Wild3World.BattleEscapedOrLostFlag, 0);
        }
    }

    private void OpCall(ScriptContext context)
    {
        uint target = context.Reader.ReadUInt24();
        if (target == NoOpCallTarget) return;
        context.Call(AddressToOffset(context.Program, target));
        if (context.Machine.Depth > MaxCallDepth) MaxCallDepth = context.Machine.Depth;
    }

    private void OpExit(ScriptContext context)
    {
        _loops.Clear();
        _args.Clear();
        _argFrames.Clear();
        WaitingForMessage = false;
        WaitFrames = 0;
        // SCUS_972.03 0x001731E4..0x00173204: OpExit clears post-battle flags 2008 and 2009.
        context.Host.SetGameValue(Wild3World.BattleReturnedFlag, 0);
        context.Host.SetGameValue(Wild3World.BattleEscapedOrLostFlag, 0);
        context.Abort();
    }

    private void OpWinOpen(ScriptContext context)
    {
        _windowMode = context.Reader.ReadByte();
        _speakerId = context.Reader.ReadInt16();
        short style = 0, x = 0, y = 0, w = 0, h = 0;
        if (_windowMode == 3)
        {
            style = context.Reader.ReadInt16();
            x = context.Reader.ReadInt16();
            y = context.Reader.ReadInt16();
            w = context.Reader.ReadInt16();
            h = context.Reader.ReadInt16();
        }
        else if (_windowMode == 4)
        {
            style = context.Reader.ReadInt16();
            x = context.Reader.ReadInt16();
            y = context.Reader.ReadInt16();
        }
        var win = new WildArmsWindow(_windowMode, _speakerId, style, x, y, w, h);
        CurrentWindow = win;
        context.Host.OpenWindow(win);
    }

    private void OpWinClose(ScriptContext context)
    {
        _speakerId = -1;
        _windowMode = 0;
        CurrentWindow = null;
        WaitingForMessage = false;
        context.Host.CloseMessage();
    }

    private void OpWinCloseWait(ScriptContext context)
    {
        OpWinClose(context);
        WaitMode = -5;
        WaitFrames = 1;
        context.Wait();
    }

    private void OpText(ScriptContext context) => ShowDecodedText(context, allowAutoAdvance: true);

    private void OpTextWait(ScriptContext context) => ShowDecodedText(context, allowAutoAdvance: false);

    private void ShowDecodedText(ScriptContext context, bool allowAutoAdvance)
    {
        ReadOnlySpan<byte> raw = context.Reader.ReadBytes(context.Reader.Remaining);
        int textLength = raw.Length > 0 ? raw.Length - 1 : 0;
        string decoded = DecodeEventText(context, raw[..textLength], out string? inlineSpeaker, out int autoAdvanceFrames, out int bust, out int choice, out List<int>? pageHolds);
        bool goesOn = (raw[..textLength].IndexOf((byte)0x15) >= 0 || raw[..textLength].IndexOf((byte)0x14) >= 0) && autoAdvanceFrames == 120;
        WaitingForMessage = !goesOn;
        // a speaker named once in a scene keeps the name: the Hobgob Boss's later lines carry no header of their own
        if (!string.IsNullOrEmpty(inlineSpeaker) && _speakerId >= 0) _speakerNames[_speakerId] = inlineSpeaker;
        string speaker = !string.IsNullOrEmpty(inlineSpeaker)
            ? inlineSpeaker
            : _speakerId >= 0 && _speakerNames.TryGetValue(_speakerId, out string? named)
                ? named
                // the window's speaker number names a Drifter by itself (0 to 7); anyone else is named in the text
                : _speakerId < Wild3Catalog.PeopleNameBase
                    ? _world?.DrifterName(_speakerId % Wild3World.DrifterCount) ?? _catalog?.ResolveSpeakerName(_speakerId) ?? ""
                    : "";
        bool timed = allowAutoAdvance && !goesOn;
        context.Host.ShowMessage(new WildArmsMessage(speaker, bust, decoded, timed ? autoAdvanceFrames : 0, choice, timed ? pageHolds : null));
        // a text that ends in 0x15 leaves its window up and lets the script go on, as D50's Character Selection does
        if (!goesOn) context.Wait();
    }

    private void OpAssign(ScriptContext context)
    {
        int value = EvalExpr(context);
        _accumulator = AssignExpr(context, value);
    }

    private void OpJump(ScriptContext context)
    {
        uint target = context.Reader.ReadUInt24();
        context.Jump(AddressToOffset(context.Program, target));
    }

    private void OpBreak(ScriptContext context)
    {
        uint target = context.Reader.ReadUInt24();
        if (_loops.Count > 0) _loops.RemoveAt(_loops.Count - 1);
        if (_loops.Count == 0) _loopWraps = 0;
        context.Jump(AddressToOffset(context.Program, target));
    }

    private void OpBranchIfFalse(ScriptContext context)
    {
        int condition = EvalExpr(context);
        uint target = context.Reader.ReadUInt24();
        if (condition == 0)
            context.Jump(AddressToOffset(context.Program, target));
    }

    private void OpWhile(ScriptContext context)
    {
        int startOffset = context.Address - (int)context.Program.Origin;
        int condition = EvalExpr(context);
        uint endAddress = context.Reader.ReadUInt24();
        int endOffset = AddressToOffset(context.Program, endAddress);
        if (_loops.Count == 0 || _loops[^1].StartOffset != startOffset)
            _loops.Add(new LoopFrame(startOffset, endOffset));
        if (condition == 0)
        {
            if (_loops.Count > 0) _loops.RemoveAt(_loops.Count - 1);
            if (_loops.Count == 0) _loopWraps = 0;
            context.Jump(endOffset);
        }
    }

    private void OpWait(ScriptContext context)
    {
        short mode = context.Reader.ReadInt16();
        short arg = 0;
        if (mode is -6 or -8 or -7 or -14 or -13 or -15 or -2)
            arg = context.Reader.ReadInt16();
        // SCUS_972.03 0x001744E4..0x0017456C: OpWait(-2) resolves actor -1, <= -200 (V[319+id]), and -104 (101 + leader).
        if (mode == -2)
            arg = ResolveRetailActiveLeaderActorId(ResolveRetailOpcodeActorId(context, arg));
        WaitArg = arg;
        if (mode > 0)
        {
            WaitMode = 0;
            WaitFrames = mode;
        }
        else if (mode is -14 or -15)
        {
            WaitMode = mode;
            WaitFrames = arg > 0 ? arg : 1;
        }
        else
        {
            WaitMode = mode;
            WaitFrames = 1;
        }
        context.Wait();
    }

    private void OpStageHook(ScriptContext context)
    {
        ushort rawHook = context.Reader.ReadUInt16();
        // STG/STGEVTP.BIN +0x86dc takes |hookId| before indexing the 1-based stride-8 table at 0x002EBEB0 (2001..2177).
        short signedHook = unchecked((short)rawHook);
        int hook = signedHook == short.MinValue ? rawHook : Math.Abs((int)signedHook);
        LastStageHook = hook;
        OnStageHook?.Invoke((ushort)hook);
        int v1 = context.Variables.Count > 1 ? context.Variables[1] : 0;
        int v2 = context.Variables.Count > 2 ? context.Variables[2] : 0;
        int v3 = context.Variables.Count > 3 ? context.Variables[3] : 0;
        int v4 = context.Variables.Count > 4 ? context.Variables[4] : 0;
        int v5 = context.Variables.Count > 5 ? context.Variables[5] : 0;
        int v6 = context.Variables.Count > 6 ? context.Variables[6] : 0;
        context.Host.InvokeStageHook(hook, v1, v2, v3, v4, v5, v6);
        // Hook 2005 is not a letterbox: the retail longplay shows no bars through the D50 opening, which calls it.
        switch (hook)
        {
            case 2001:
                // SCUS_972.03 0x001a43b0: clears V[0] when field input bit 0x00800000 is set.
                if ((FieldInputFlags & 0x00800000) != 0 && context.Variables.Count > 0)
                    context.Variables[0] = 0;
                break;
            case 2002:
                context.Host.SetCameraPoint(v1 == 1, v2, v3, v4, 0);
                break;
            case 2003:
                // SCUS_972.03 0x001a44c0: snaps active render camera eye & target immediately to cutscene eye/target.
                CameraSnapRequested = true;
                context.Host.SetCameraPoint(false, (int)MathF.Round(CameraEye.X), (int)MathF.Round(CameraEye.Y), (int)MathF.Round(CameraEye.Z), 0);
                context.Host.SetCameraPoint(true, (int)MathF.Round(CameraTarget.X), (int)MathF.Round(CameraTarget.Y), (int)MathF.Round(CameraTarget.Z), 0);
                break;
            case 2004:
                // SCUS_972.03 0x001a46d0 (23 calls / 18 stages): signed shortest PS2 angle delta (-2048..+2048)
                // between actor V[1]'s facing and player's facing -> V[0] (-1 if actor invalid/not visible).
                if (context.Variables.Count > 0)
                {
                    int aid = ResolveHookActorSlot(v1);
                    if (aid < 0 || aid >= _actorVisible.Length || (aid > 0 && !_actorVisible[aid]))
                    {
                        context.Variables[0] = -1;
                    }
                    else
                    {
                        int delta = ((ActorFacing(aid) - ActorFacing(0)) % 4096 + 4096) % 4096;
                        if (delta > 2048) delta -= 4096;
                        context.Variables[0] = delta;
                    }
                }
                break;
            case 2022:
                // SCUS_972.03 0x001a6260 (17 calls / 17 stages): sets cutscene camera Eye (0x669120) X/Y/Z from V[1..3]
                // (-1 leaves an axis unchanged; (V[4] & 0x7000) != 0 adds relative delta).
                {
                    bool rel = (v4 & 0x7000) != 0;
                    float nx = v1 == -1 ? CameraEye.X : (rel ? CameraEye.X + v1 : v1);
                    float ny = v2 == -1 ? CameraEye.Y : (rel ? CameraEye.Y + v2 : v2);
                    float nz = v3 == -1 ? CameraEye.Z : (rel ? CameraEye.Z + v3 : v3);
                    CameraEye = (nx, ny, nz);
                    context.Host.SetCameraPoint(false, (int)MathF.Round(nx), (int)MathF.Round(ny), (int)MathF.Round(nz), 0);
                }
                break;
            case 2023:
                // SCUS_972.03 0x001a6510 (34 calls / 34 stages): sets cutscene camera LookAt/Target (0x669130) X/Y/Z from V[1..3]
                // (-1 leaves an axis unchanged; (V[4] & 0x7000) != 0 adds relative delta).
                {
                    bool rel = (v4 & 0x7000) != 0;
                    float nx = v1 == -1 ? CameraTarget.X : (rel ? CameraTarget.X + v1 : v1);
                    float ny = v2 == -1 ? CameraTarget.Y : (rel ? CameraTarget.Y + v2 : v2);
                    float nz = v3 == -1 ? CameraTarget.Z : (rel ? CameraTarget.Z + v3 : v3);
                    CameraTarget = (nx, ny, nz);
                    context.Host.SetCameraPoint(true, (int)MathF.Round(nx), (int)MathF.Round(ny), (int)MathF.Round(nz), 0);
                }
                break;
            case 2024:
                // SCUS_972.03 0x001a67c0 (47 calls / 47 stages): focuses camera target on actor V[1]
                // (0/-1 = player, -100..-103 = party slot 0..3, positive = stage actor).
                {
                    int aid = ResolveHookActorSlot(v1);
                    CameraFocusActor = aid;
                    if (aid >= 0 && aid < _actorPositions.Length)
                    {
                        var pos = _actorPositions[aid];
                        CameraTarget = pos;
                        context.Host.SetCamera(new WildArmsCamera((int)MathF.Round(pos.X), (int)MathF.Round(pos.Z), (int)MathF.Round(pos.Y), aid, 0));
                    }
                }
                break;
            case 2040:
                // SCUS_972.03 0x001a8830 (31 calls / 28 stages): clears cutscene lock flag (0x668DD2 = 0).
                CutsceneLockFlag = false;
                break;
            case 2041:
                // SCUS_972.03 0x001a8840: sets event pause/lock flag (0x664578 = 1).
                EventPauseFlag = true;
                break;
            case 2069:
                // SCUS_972.03 0x001ab690 (16 calls / 16 stages): adjusts visible actor V[1] (-1 = active leader)
                // Y-coordinate (+452) by V[2] * 0.05f (0x3D4CCCCD); writes -2 if missing, -3 if hidden into V[0].
                {
                    int aid = ResolveHookActorSlot(v1);
                    if (aid < 0 || aid >= _actorPositions.Length)
                    {
                        if (context.Variables.Count > 0) context.Variables[0] = -2;
                    }
                    else if (aid > 0 && !_actorVisible[aid])
                    {
                        if (context.Variables.Count > 0) context.Variables[0] = -3;
                    }
                    else
                    {
                        var p = _actorPositions[aid];
                        float ny = p.Y + v2 * 0.05f;
                        _actorPositions[aid] = (p.X, ny, p.Z);
                        context.Host.MoveActor(aid, new WildArmsMove((int)MathF.Round(p.X), (int)MathF.Round(p.Z), (int)MathF.Round(ny), 0, false));
                    }
                }
                break;
            case 2091:
                // SCUS_972.03 0x001b1280 (34 calls / 34 stages): copies actor V[2]'s position (+32) into actor V[1],
                // and when (V[3] & 0x100) != 0 also copies actor V[2]'s facing (+16).
                {
                    int dst = ResolveHookActorSlot(v1);
                    int src = ResolveHookActorSlot(v2);
                    if (dst >= 0 && dst < _actorPositions.Length && src >= 0 && src < _actorPositions.Length)
                    {
                        var pos = _actorPositions[src];
                        _actorPositions[dst] = pos;
                        context.Host.MoveActor(dst, new WildArmsMove((int)MathF.Round(pos.X), (int)MathF.Round(pos.Z), (int)MathF.Round(pos.Y), 0, false));
                        if ((v3 & 0x100) != 0)
                        {
                            int rot = _actorFacings[src];
                            _actorFacings[dst] = rot;
                            context.Host.FaceActor(dst, rot);
                        }
                    }
                }
                break;
            case 2092:
                // SCUS_972.03 0x001b1350 (34 calls / 34 stages): stores (short)V[1] into stage motion/parameter register 0x66460C.
                StageMotionParam = (short)v1;
                break;
            case 2095:
                // SCUS_972.03 0x001b1420 (33 calls / 33 stages): swaps player (actor 0) position with actor V[1]'s position.
                {
                    int other = ResolveHookActorSlot(v1);
                    if (other > 0 && other < _actorPositions.Length)
                    {
                        var p0 = _actorPositions[0];
                        var pOther = _actorPositions[other];
                        _actorPositions[0] = pOther;
                        _actorPositions[other] = p0;
                        context.Host.MoveActor(0, new WildArmsMove((int)MathF.Round(pOther.X), (int)MathF.Round(pOther.Z), (int)MathF.Round(pOther.Y), 0, false));
                        context.Host.MoveActor(other, new WildArmsMove((int)MathF.Round(p0.X), (int)MathF.Round(p0.Z), (int)MathF.Round(p0.Y), 0, false));
                    }
                }
                break;
            case 2110:
                // SCUS_972.03 0x001b5420 (19 calls / 19 stages): zeroes event scratch registers V[20..29].
                for (int r = 20; r < 30 && r < context.Variables.Count; r++)
                    context.Variables[r] = 0;
                break;
            case 2114:
                // SCUS_972.03 0x001b4200 -> jal 0x0028d610 (56 calls / 56 stages): selects the chapter-appropriate
                // "To Be Continued" movie (V[0] = 94..97: STOP01..STOP04.PSS) from story flags 124/118/91/108/105,
                // writes it into V[0], and arms scripted PSS movie playback (0x20000000).
                {
                    int selectedMovie = Wild3World.SelectRetailEndingMovieId(id => context.Host.GetGameValue(id), _random);
                    if (context.Variables.Count > 0) context.Variables[0] = selectedMovie;
                    LastRequestedMovieId = selectedMovie;
                    ScriptMovieActive = true;
                }
                break;
            case 2116:
                // SCUS_972.03 0x001b6f20 (7 calls / 7 stages): resets temporary field tools, radar, and transition locks.
                ActiveFieldToolsCleared = true;
                RadarActive = false;
                CutsceneLockFlag = false;
                EventPauseFlag = false;
                break;
            case 2141:
                // SCUS_972.03 0x001ba710 (21 calls / 21 stages): saves return spawn point (0x668DA4..0x668DB0).
                // When V[5] == 1, snapshots player (actor 0) current position & facing; otherwise uses V[1..3] and V[4] * PI / 2048.
                if (v5 == 1)
                {
                    var p0 = _actorPositions[0];
                    SavedReturnPoint = (p0.X, p0.Y, p0.Z, _actorFacings[0] * MathF.PI / 2048f);
                }
                else
                {
                    float rotRad = v4 == -1 ? SavedReturnPoint.RotYRad : (v4 * MathF.PI / 2048f);
                    SavedReturnPoint = (v1, v2, v3, rotRad);
                }
                break;
            case 2148:
                // SCUS_972.03 0x001bba30 (22 calls / 22 stages): clears (V[2]==0) or sets (V[2]!=0) actor V[1] shadow/bit 0x4000 (+22).
                {
                    int aid = ResolveHookActorSlot(v1);
                    if (aid >= 0 && aid < _actorShadowFlags.Length)
                        _actorShadowFlags[aid] = v2 != 0;
                    context.Host.SetActorShadow(aid, v2 != 0);
                }
                break;
            case 2026:
                // SCUS_972.03 0x001a6c90: sets PendingStageModule (0x664898) and PendingStageSlice (0x66489A) when != -1.
                if (v1 != -1) PendingPreloadStageModule = v1;
                if (v2 != -1) PendingPreloadMapSlice = v2;
                break;
            case 2057:
                // SCUS_972.03 0x0012ecd0: cancels/resets all active field tools (0x664600..0x6647DC).
                ActiveFieldToolsCleared = true;
                RadarActive = false;
                break;
            case 2061:
                // SCUS_972.03 0x001aa9f0: repositions player (V[1]==0) or actor V[1] to (V[2], V[3], V[4]) and rot V[5], skipping -1.
                {
                    int aid = ResolveHookActorSlot(v1);
                    if (aid >= 0 && aid < _actorPositions.Length)
                    {
                        var cur = _actorPositions[aid];
                        _actorPositions[aid] = (v2 == -1 ? cur.X : v2, v3 == -1 ? cur.Y : v3, v4 == -1 ? cur.Z : v4);
                    }
                    if (v5 != -1)
                    {
                        if (aid >= 0 && aid < _actorFacings.Length) _actorFacings[aid] = v5;
                        context.Host.FaceActor(aid, v5);
                    }
                }
                break;
            case 2068:
                // SCUS_972.03 0x001ab560: reads actor V[1] (-1 = active player) facing angle into V[0].
                if (context.Variables.Count > 0)
                {
                    int targetActor = v1 == -1 ? 0 : v1;
                    context.Variables[0] = ActorFacing(targetActor);
                }
                break;
            case 2081:
                // SCUS_972.03 0x001af7e0: reads active player retail tool index (0..11, 0x002D6478) into V[0].
                if (context.Variables.Count > 0 && _world is not null)
                    context.Variables[0] = _world.ActiveDrifterRetailToolId;
                break;
            case 2093:
                // SCUS_972.03 0x001b1370: reads actor V[1]'s active animation/state halfword (+196) into V[0].
                if (context.Variables.Count > 0)
                    context.Variables[0] = ActorAnimationId(v1);
                break;
            case 2094:
                // SCUS_972.03 0x001b13c0: reads actor V[1]'s active flag bit 1 ((*(u32*)(actor + 124) & 2) != 0) into V[0].
                if (context.Variables.Count > 0)
                    context.Variables[0] = IsActorVisible(v1) ? 1 : 0;
                break;
            case 2096:
                // SCUS_972.03 0x001b14d0: queries actor V[1] (0=leader, -100..-103=drifter 0..3, >0=stage actor) active anim ID into V[0].
                if (context.Variables.Count > 0)
                {
                    int aid = v1 <= -100 && v1 >= -103 ? (-100 - v1) : v1;
                    context.Variables[0] = ActorAnimationId(aid);
                }
                break;
            case 2100:
                // SCUS_972.03 0x001b3e50: sets actor V[1]'s visibility/collision flag bit 4 from V[2] & 1.
                {
                    int aid = v1 <= -100 && v1 >= -103 ? (-100 - v1) : v1;
                    if (aid >= 0 && aid < _actorVisible.Length) _actorVisible[aid] = (v2 & 1) != 0;
                }
                break;
            case 2103:
                // SCUS_972.03 0x001b40c0: plays retail PSS anime movie indexed by V[0] - 81 (81..97: open01..open12, stop01..04, end001).
                if (context.Variables.Count > 0 && context.Variables[0] >= Wild3Executable.ScriptMovieBaseIndex
                    && context.Variables[0] < Wild3Executable.ScriptMovieBaseIndex + Wild3Executable.MovieTableCount)
                {
                    LastRequestedMovieId = context.Variables[0];
                }
                break;
            case 2108:
                // SCUS_972.03 0x001b53f0: explicit retail no-op (jr ra; move v0, a0).
                break;
            case 2173:
                // SCUS_972.03 0x001c39b0: queries whether actor V[1] is currently moving (vel.x != 0 || vel.z != 0) into V[0].
                if (context.Variables.Count > 0)
                    context.Variables[0] = IsActorMoving(v1) ? 1 : 0;
                break;
            case 2088:
                // SCUS_972.03 0x001b1080: Radar/Search control (V[1]==1 trigger, V[1]==2 query -> V[0], else clear).
                if (context.Variables.Count > 0) context.Variables[0] = 0;
                if (v1 == 1) RadarActive = true;
                else if (v1 == 2)
                {
                    if (RadarActive && context.Variables.Count > 0) context.Variables[0] = 1;
                }
                else RadarActive = false;
                break;
            case 2109:
                // SCUS_972.03 0x001b5400: clears V[0] when input cancel bit 0x0800 is set.
                if ((FieldInputFlags & 0x0800) != 0 && context.Variables.Count > 0)
                    context.Variables[0] = 0;
                break;
            case 2130:
                // SCUS_972.03 0x001b7db0 -> 0x001a0940: plays sound effect V[1] (bank 0x81 if V[2]==0 else 0x01).
                context.Host.PlaySound(new WildArmsSound(0, v1, 127, 0));
                break;
            case 2142:
                // SCUS_972.03 0x001ba800: queries field interaction readiness into V[0] (1 when idle/interactive, else 0).
                if (context.Variables.Count > 0)
                    context.Variables[0] = FieldInteractive ? 1 : 0;
                break;
            case 2171:
                // SCUS_972.03 0x001c38c0: sets/clears player+0x160 bit 2 from V[1] != 0.
                PlayerFlagBit2 = v1 != 0;
                break;
            case 2175:
                // SCUS_972.03 0x001c3ae0: checks whether party slot V[1] (0..3) is active & alive -> V[9] = 1 or 0.
                if (context.Variables.Count > 9)
                {
                    bool alive = _world is not null
                        && v1 >= 0 && v1 < 4 && v1 < _world.Party.Count
                        && _world.Party[v1].Hp > 0
                        && !_world.Party[v1].Status.HasFlag(Wild3Status.Bronze);
                    context.Variables[9] = alive ? 1 : 0;
                }
                break;
            case 2006:
                context.Host.SetCameraPoint(v1 == 1, v2, v3, v4, v5);
                break;
            case 2012:
                // SCUS_972.03 0x001a5090: copy active render camera Eye (0x669160) to cutscene camera Eye (0x669120).
                CameraEye = ActiveCameraEye;
                context.Host.SetCameraPoint(false, (int)MathF.Round(CameraEye.X), (int)MathF.Round(CameraEye.Y), (int)MathF.Round(CameraEye.Z), 0);
                break;
            case 2013:
                // SCUS_972.03 0x001a50c0: save current camera eye/target snapshot.
                SavedCameraEye = CameraEye;
                SavedCameraTarget = CameraTarget;
                HasSavedCamera = true;
                break;
            case 2015:
                // SCUS_972.03 0x001a5240: restore saved camera snapshot.
                if (HasSavedCamera)
                {
                    CameraEye = SavedCameraEye;
                    CameraTarget = SavedCameraTarget;
                    context.Host.SetCameraPoint(false, (int)MathF.Round(CameraEye.X), (int)MathF.Round(CameraEye.Y), (int)MathF.Round(CameraEye.Z), 0);
                    context.Host.SetCameraPoint(true, (int)MathF.Round(CameraTarget.X), (int)MathF.Round(CameraTarget.Y), (int)MathF.Round(CameraTarget.Z), 0);
                }
                break;
            case 2016:
                // SCUS_972.03 0x001a5300: restore saved camera target (V[1]==0) or eye (V[1]!=0) over V[3] frames (0 = immediate).
                if (HasSavedCamera)
                {
                    int frames = Math.Max(0, v3);
                    if (v1 == 0)
                    {
                        CameraTarget = SavedCameraTarget;
                        context.Host.SetCameraPoint(true, (int)MathF.Round(SavedCameraTarget.X), (int)MathF.Round(SavedCameraTarget.Y), (int)MathF.Round(SavedCameraTarget.Z), frames);
                    }
                    else
                    {
                        CameraEye = SavedCameraEye;
                        context.Host.SetCameraPoint(false, (int)MathF.Round(SavedCameraEye.X), (int)MathF.Round(SavedCameraEye.Y), (int)MathF.Round(SavedCameraEye.Z), frames);
                    }
                }
                break;
            case 2019:
                // SCUS_972.03 0x001a5850 / 0x001a5c80 (40 calls / 40 stages): open treasure chest lid over V[2] frames.
                // Plays chest-creak SFX (0x00010080), swings lid ~2.35 rad, writes V[0]=1 (or 0 if already opened).
                {
                    int aid = ResolveHookActorSlot(v1);
                    if (aid < 0 || aid >= _actorChestOpened.Length)
                    {
                        if (context.Variables.Count > 0) context.Variables[0] = -2;
                    }
                    else if (_actorChestOpened[aid])
                    {
                        if (context.Variables.Count > 0) context.Variables[0] = 0;
                    }
                    else
                    {
                        _actorChestOpened[aid] = true;
                        int frames = Math.Max(1, v2);
                        context.Host.PlaySound(new WildArmsSound(0, 0x00010080, 127, 0));
                        _timedHooks.Add(new TimedHookTask
                        {
                            Kind = TimedHookKind.ChestOpen,
                            HookId = 2019,
                            ActorId = aid,
                            Axis = 0,
                            RemainingFrames = frames,
                            TotalFrames = frames,
                            Delta0 = 2.35f / frames,
                        });
                        if (context.Variables.Count > 0) context.Variables[0] = 1;
                    }
                }
                break;
            case 2020:
                {
                    int aid = ResolveHookActorSlot(v1);
                    if (aid >= 0 && aid < _actorAlphas.Length) _actorAlphas[aid] = Math.Clamp(v2, 0, 255);
                    context.Host.SetActorAlpha(v1, v2);
                }
                break;
            // 2029 is the field's own brightness, 2030 a party Drifter's by place in the party (the actor the script
            // names -100 - place), 2031 and 2033 a stage actor's; 4096 is as built. D50's Character Selection sets the
            // field to 1024 and lights the chosen Drifter at 4096 against the others at 1024.
            case 2029:
                FieldBrightness = (
                    v1 == -1 ? FieldBrightness.R : v1,
                    v2 == -1 ? FieldBrightness.G : v2,
                    v3 == -1 ? FieldBrightness.B : v3);
                context.Host.SetFieldBrightness(v1, v2, v3);
                break;
            case 2030:
                {
                    int slot = ResolveHookActorSlot(-100 - v1);
                    if (slot >= 0 && slot < _actorTints.Length)
                    {
                        var cur = _actorTints[slot];
                        _actorTints[slot] = (v2 == -1 ? cur.R : v2, v3 == -1 ? cur.G : v3, v4 == -1 ? cur.B : v4);
                    }
                    context.Host.SetActorTint(-100 - v1, v2, v3, v4);
                }
                break;
            case 2031:
            case 2033:
                {
                    int aid = ResolveHookActorSlot(v1);
                    if (aid >= 0 && aid < _actorTints.Length)
                    {
                        var cur = _actorTints[aid];
                        _actorTints[aid] = (v2 == -1 ? cur.R : v2, v3 == -1 ? cur.G : v3, v4 == -1 ? cur.B : v4);
                    }
                    context.Host.SetActorTint(v1, v2, v3, v4);
                }
                break;
            case 2032:
                // SCUS_972.03 0x001a73c0: set party/model actor V[1] scale in 12-bit fixed point (4096=1.0), skipping -1.
                {
                    int aid = ResolveHookActorSlot(v1);
                    if (aid >= 0 && aid < _actorScales.Length)
                    {
                        var cur = _actorScales[aid];
                        var next = (v2 == -1 ? cur.X : v2, v3 == -1 ? cur.Y : v3, v4 == -1 ? cur.Z : v4);
                        _actorScales[aid] = next;
                        context.Host.ScaleActor(aid, next.Item1, next.Item2, next.Item3);
                    }
                }
                break;
            case 2037:
                // SCUS_972.03 0x001a8280 -> 0x001a8200: trigger camera quake (20 frames, intensity 10.0f) + rumble SFX 0x4008.
                CameraShakeFrames = 20;
                CameraShakeIntensity = 10f;
                CameraEye = ActiveCameraEye;
                context.Host.PlaySound(new WildArmsSound(0, 0x4008, 127, 0));
                break;
            case 2039:
                // SCUS_972.03 0x001a8380 / 0x001a86f0 (29 calls / 29 stages): rotate actor V[1] around axis V[2] (0=X,1=Y,2=Z)
                // by/to angle V[4] (PS2 units, 2048=PI) with direction V[3] (1=CW,-1=CCW,0=shortest) over V[5] frames; (V[6]&0x7000)!=0 relative.
                {
                    int aid = ResolveHookActorSlot(v1);
                    if (v2 < 0 || v2 > 2)
                    {
                        if (context.Variables.Count > 0) context.Variables[0] = -2;
                        break;
                    }
                    if (aid >= 0 && aid < _actorEulerRad.Length)
                    {
                        var euler = _actorEulerRad[aid];
                        float current = v2 == 0 ? euler.X : (v2 == 1 ? euler.Y : euler.Z);
                        float argRad = v4 * MathF.PI / 2048f;
                        bool rel = (v6 & 0x7000) != 0;
                        float delta;
                        if (rel)
                        {
                            delta = argRad;
                        }
                        else
                        {
                            float target = WrapAnglePi(argRad);
                            delta = target - current;
                            if (v3 == 1 && delta < 0f) delta += MathF.Tau;
                            else if (v3 == -1 && delta > 0f) delta -= MathF.Tau;
                            else if (v3 == 0) delta = WrapAnglePi(delta);
                        }
                        if (v5 <= 0)
                        {
                            ApplyActorAxisEuler(aid, v2, WrapAnglePi(current + delta), context.Host);
                        }
                        else
                        {
                            _timedHooks.Add(new TimedHookTask
                            {
                                Kind = TimedHookKind.ActorAxisRotate,
                                HookId = 2039,
                                ActorId = aid,
                                Axis = v2,
                                RemainingFrames = v5,
                                TotalFrames = v5,
                                Delta0 = delta / v5,
                                Target0 = WrapAnglePi(current + delta),
                            });
                        }
                    }
                }
                break;
            case 2046:
                // SCUS_972.03 0x001a4510: snap player facing to nearest 8-way octant (512 PS2 units = 45 degrees).
                {
                    int f = ((_actorFacings[0] % 4096) + 4096) % 4096;
                    int snapped = (((f + 256) / 512) * 512) & 0xFFF;
                    _actorFacings[0] = snapped;
                    context.Host.FaceActor(0, snapped);
                }
                break;
            case 2049:
                // SCUS_972.03 0x001a92c0 (init) / 0x001a9320 (tick) (14 calls / 7 stages): the screen fade.
                // The retail init asks 0x001a9260 whether a fade is already running; if one is, it
                // takes the same slot over and flips it to fade *out* (slot+0x00 = 1, slot+0x02 = 128),
                // otherwise it takes a fresh slot with slot+0x00 = 0 and slot+0x02 = 0 to fade *in*.
                // The tick moves the counter at slot+0x02 by two a frame -- up to 128 when fading in
                // (64 frames) and down past zero when fading out (65 frames), which is when the hook
                // frees its slot (0x001a94A4).
                {
                    TimedHookTask? existing = _timedHooks.Find(t => t.Kind == TimedHookKind.ScreenFadeOverlay);
                    if (existing is not null)
                    {
                        // The retail fade keeps its own counter and only the direction flips.
                        existing.Phase = 1;
                        existing.Value0 = 128f;
                        existing.RemainingFrames = 65;
                        existing.TotalFrames = 65;
                    }
                    else
                    {
                        _timedHooks.Add(new TimedHookTask
                        {
                            Kind = TimedHookKind.ScreenFadeOverlay,
                            HookId = 2049,
                            Phase = 0,
                            Value0 = 0f,
                            RemainingFrames = 64,
                            TotalFrames = 64,
                        });
                    }
                }
                break;
            case 2053:
                // SCUS_972.03 0x001a9e70 (22 calls / 15 stages): ladder/elevator Y-step & [V[1], V[2]] bounds check -> V[0].
                {
                    var p = _actorPositions[0];
                    float ny = p.Y;
                    if ((FieldInputFlags & 0x1) != 0) ny -= 2f;
                    else if ((FieldInputFlags & 0x2) != 0) ny += 2f;
                    _actorPositions[0] = (p.X, ny, p.Z);
                    if (context.Variables.Count > 0)
                        context.Variables[0] = ny < v1 ? -1 : (ny > v2 ? 1 : 0);
                    CameraTarget = (p.X, ny - 80f, p.Z);
                    context.Host.SetCameraPoint(true, (int)MathF.Round(p.X), (int)MathF.Round(ny - 80f), (int)MathF.Round(p.Z), 0);
                }
                break;
            case 2054:
                // SCUS_972.03 0x001aa000: set camera vertical FOV in hundredths of a degree (e.g. 4500 = 45.0 deg).
                if (v1 > 0)
                    CameraFovDegrees = Math.Clamp(v1 / 100f, 10f, 120f);
                break;
            case 2055:
                // SCUS_972.03 0x001aa090 (7 calls / 7 stages): bit-test ((V[V[1]] >> (V[2] - 1)) & 1) -> V[9].
                if (context.Variables.Count > 9)
                {
                    int idx = NormalizeVariableIndex(v1, context.Variables.Count);
                    int bit = v2 - 1;
                    context.Variables[9] = idx >= 0 && bit >= 0 && bit < 32
                        ? ((context.Variables[idx] >> bit) & 1)
                        : 0;
                }
                break;
            case 2056:
                // SCUS_972.03 0x001aa0d0 (8 calls / 8 stages): bit-set V[V[1]] |= (1 << (V[2] - 1)).
                {
                    int idx = NormalizeVariableIndex(v1, context.Variables.Count);
                    int bit = v2 - 1;
                    if (idx >= 0 && bit >= 0 && bit < 32)
                        context.Variables[idx] |= (1 << bit);
                }
                break;
            case 2060:
                // SCUS_972.03 0x001aa840 (15 calls / 15 stages): actor anim speed (V[2]), frame (V[3]), & flag bit 2 (V[4]).
                {
                    int aid = ResolveHookActorSlot(v1);
                    if (aid >= 0 && aid < _actorAnimSpeeds.Length)
                    {
                        if (v2 != -1)
                            _actorAnimSpeeds[aid] = v2 == -2 ? 1000 : (v2 == -3 ? -1000 : v2);
                        if (v3 != -1)
                            _actorAnimFrames[aid] = v3;
                        _actorFlagBit2[aid] = v4 != 0;
                    }
                }
                break;
            case 2062:
            case 2083:
                // SCUS_972.03 0x001aaf70 / 0x001ab140 (2062) & 0x001b0b00 / 0x001b0c30 (2083):
                // timed actor alpha fade (V[1]=actor, V[2]=mode [0=opaque 128], V[3]=start, V[4]=end, V[5]=frames; hidden actor -> V[0]=-3).
                {
                    int aid = ResolveHookActorSlot(v1);
                    if (aid < 0 || aid >= _actorAlphas.Length)
                    {
                        if (hook == 2083 && context.Variables.Count > 0) context.Variables[0] = 0;
                        break;
                    }
                    if (aid > 0 && !_actorVisible[aid])
                    {
                        if (context.Variables.Count > 0) context.Variables[0] = -3;
                        break;
                    }
                    int startAlpha = v2 == 0 ? 128 : Math.Clamp(v3, 0, 255);
                    _actorAlphas[aid] = startAlpha;
                    context.Host.SetActorAlpha(v1, startAlpha);
                    if (v5 <= 0)
                    {
                        int endAlpha = v2 == 0 ? 128 : Math.Clamp(v4, 0, 255);
                        _actorAlphas[aid] = endAlpha;
                        context.Host.SetActorAlpha(v1, endAlpha);
                    }
                    else
                    {
                        int targetAlpha = v2 == 0 ? 128 : Math.Clamp(v4, 0, 255);
                        _timedHooks.Add(new TimedHookTask
                        {
                            Kind = TimedHookKind.ActorAlphaFade,
                            HookId = hook,
                            ActorId = v1,
                            RemainingFrames = v5,
                            TotalFrames = v5,
                            Value0 = startAlpha,
                            Target0 = targetAlpha,
                            Delta0 = (targetAlpha - startAlpha) / (float)v5,
                        });
                    }
                }
                break;
            case 2064:
                // SCUS_972.03 0x001aa110 (3 calls / 3 stages): bit-clear V[V[1]] &= ~(1 << (V[2] - 1)).
                {
                    int idx = NormalizeVariableIndex(v1, context.Variables.Count);
                    int bit = v2 - 1;
                    if (idx >= 0 && bit >= 0 && bit < 32)
                        context.Variables[idx] &= ~(1 << bit);
                }
                break;
            case 2066:
                // SCUS_972.03 0x001ab420 -> 0x0018fdc0 (5 calls / 5 stages): V[V[1]] = random integer in [V[2], V[3]] inclusive.
                {
                    int idx = NormalizeVariableIndex(v1, context.Variables.Count);
                    if (idx >= 0)
                    {
                        int lo = Math.Min(v2, v3);
                        int hi = Math.Max(v2, v3);
                        long range = (long)hi - lo + 1L;
                        context.Variables[idx] = range <= 1 ? lo : lo + (int)(_random.NextInt64(range));
                    }
                }
                break;
            case 2073:
                // SCUS_972.03 0x001aca80 / 0x001acc30 (21 calls / 21 stages): PS2 GS FOGCOL & distance divisor (V[1]=enable, V[2..4]=RGB 0..255, V[5]=divisor, V[6]=frames).
                {
                    _timedHooks.RemoveAll(t => t.Kind == TimedHookKind.SceneAmbientFade);
                    var cur = SceneAmbientColor;
                    int nr = v2 == -1 ? cur.R : Math.Clamp(v2, 0, 255);
                    int ng = v3 == -1 ? cur.G : Math.Clamp(v3, 0, 255);
                    int nb = v4 == -1 ? cur.B : Math.Clamp(v4, 0, 255);
                    int np = v5 == -1 ? cur.Param : Math.Max(0, v5);
                    if (v6 <= 0)
                    {
                        SceneAmbientColor = (v1, nr, ng, nb, np);
                        var fog = new WildArmsStageFog(v1 != 0 && np > 0, nr, ng, nb, np);
                        LastStageFog = fog;
                        context.Host.SetStageFog(fog);
                    }
                    else if (v1 != 0)
                    {
                        _timedHooks.Add(new TimedHookTask
                        {
                            Kind = TimedHookKind.SceneAmbientFade,
                            HookId = 2073,
                            Phase = v1,
                            RemainingFrames = v6,
                            TotalFrames = v6,
                            ElapsedFrames = 0,
                            Value0 = cur.R,
                            Value1 = cur.G,
                            Value2 = cur.B,
                            Value3 = cur.Param,
                            Target0 = nr,
                            Target1 = ng,
                            Target2 = nb,
                            Target3 = np,
                            HoldFrames = np,
                        });
                    }
                }
                break;
            case 2085:
                // SCUS_972.03 0x001b0da0: set mount/vehicle actor (slot 40 if V[1]==0 else 41) scale (V[2..4]/1000), skipping -1.
                {
                    int aid = v1 == 0 ? 40 : 41;
                    var cur = _actorScales[aid];
                    int sx = v2 == -1 ? cur.X : (int)MathF.Round(v2 * 4096f / 1000f);
                    int sy = v3 == -1 ? cur.Y : (int)MathF.Round(v3 * 4096f / 1000f);
                    int sz = v4 == -1 ? cur.Z : (int)MathF.Round(v4 * 4096f / 1000f);
                    _actorScales[aid] = (sx, sy, sz);
                    context.Host.ScaleActor(aid, sx, sy, sz);
                }
                break;
            case 2086:
                // SCUS_972.03 0x001b0f20 -> 0x001b0ea0 (9 calls / 9 stages): reset actor V[1] position to initial spawn.
                {
                    int aid = ResolveHookActorSlot(v1);
                    if (aid >= 0 && aid < _actorPositions.Length && _actorHasInitialPosition[aid])
                    {
                        var initPos = _actorInitialPositions[aid];
                        _actorPositions[aid] = initPos;
                        context.Host.MoveActor(aid, new WildArmsMove((int)MathF.Round(initPos.X), (int)MathF.Round(initPos.Z), (int)MathF.Round(initPos.Y), 0, false));
                    }
                }
                break;
            case 2090:
                // SCUS_972.03 0x001b1150: multiply all stage actor positions by (V[1]/1000, V[2]/1000, V[3]/1000), skipping -1.
                {
                    float mx = v1 == -1 ? 1f : v1 / 1000f;
                    float my = v2 == -1 ? 1f : v2 / 1000f;
                    float mz = v3 == -1 ? 1f : v3 / 1000f;
                    for (int aid = 1; aid < _actorPositions.Length; aid++)
                    {
                        if (!_actorVisible[aid]) continue;
                        var p = _actorPositions[aid];
                        (float X, float Y, float Z) np = (p.X * mx, p.Y * my, p.Z * mz);
                        _actorPositions[aid] = np;
                        context.Host.MoveActor(aid, new WildArmsMove((int)MathF.Round(np.X), (int)MathF.Round(np.Z), (int)MathF.Round(np.Y), 0, false));
                    }
                }
                break;
            case 2113:
                // SCUS_972.03 0x001b5aa0 / 0x001b5c90 (12 calls / 12 stages): screen vignette/flash fade-in(V[1])/hold(V[2])/fade-out(V[3]); all -1 cancels.
                if (v1 == -1 && v2 == -1 && v3 == -1 && v4 == -1)
                {
                    _timedHooks.RemoveAll(t => t.Kind == TimedHookKind.ScreenVignette);
                    var cleared = new WildArmsScreenOverlay(0, 0, 0, 0, 0);
                    ActiveScreenOverlay = cleared;
                    context.Host.SetScreenOverlay(cleared);
                }
                else
                {
                    _timedHooks.RemoveAll(t => t.Kind == TimedHookKind.ScreenVignette);
                    int fadeIn = Math.Max(0, v1);
                    int hold = Math.Max(0, v2);
                    int fadeOut = Math.Max(1, v3);
                    _timedHooks.Add(new TimedHookTask
                    {
                        Kind = TimedHookKind.ScreenVignette,
                        HookId = 2113,
                        Phase = fadeIn > 0 ? 1 : 2,
                        TotalFrames = Math.Max(1, fadeIn),
                        ElapsedFrames = 0,
                        HoldFrames = hold,
                        FadeOutFrames = fadeOut,
                        RemainingFrames = fadeIn + hold + fadeOut,
                    });
                }
                break;
            case 2115:
                // SCUS_972.03 0x001b60f0 (42 calls / 21 stages): shatter destructible object actor V[1], play shatter SFX 0x4041,
                // and reveal optional drop actor V[4] (setting its actor Flag1 if present).
                {
                    context.Host.PlaySound(new WildArmsSound(0, 0x4041, 127, 0));
                    int aid = ResolveHookActorSlot(v1);
                    if (aid >= 0 && aid < _actorVisible.Length)
                    {
                        _actorVisible[aid] = false;
                        context.Host.SetActorVisible(v1, false);
                    }
                    if (v4 != -1)
                    {
                        int dropId = ResolveHookActorSlot(v4);
                        if (dropId >= 0 && dropId < _actorVisible.Length)
                        {
                            _actorVisible[dropId] = true;
                            context.Host.SetActorVisible(v4, true);
                        }
                        if (_currentImage is not null && v4 >= 0 && v4 < _currentImage.ActorDefinitions.Count)
                        {
                            short flag1 = _currentImage.ActorDefinitions[v4].Flag1;
                            if (flag1 >= 0 && flag1 < Wild3World.RetailFlagCount)
                                context.Host.SetGameValue(flag1, 1);
                        }
                    }
                    _timedHooks.Add(new TimedHookTask
                    {
                        Kind = TimedHookKind.ObjectShatter,
                        HookId = 2115,
                        ActorId = v1,
                        RemainingFrames = 16,
                        TotalFrames = 16,
                    });
                }
                break;
            case 2120:
                // SCUS_972.03 0x001b7170 / 0x001b7240 (13 calls / 13 stages): timed/repeating SFX scheduler
                // (V[1]=bank, V[2]=id, V[3]=delay, V[4]=interval, V[5]=count; bit 0x8000 cancels).
                if ((v5 & 0x8000) != 0)
                {
                    _timedHooks.RemoveAll(t => t.Kind == TimedHookKind.RepeatingSfx);
                }
                else
                {
                    _timedHooks.Add(new TimedHookTask
                    {
                        Kind = TimedHookKind.RepeatingSfx,
                        HookId = 2120,
                        Bank = v1,
                        SoundId = v2,
                        DelayFrames = v3,
                        IntervalFrames = Math.Max(1, v4),
                        RepeatCount = Math.Max(1, v5),
                        RemainingFrames = Math.Max(1, v3 + Math.Max(1, v4) * Math.Max(1, v5)),
                    });
                }
                break;
            case 2122:
                // SCUS_972.03 0x001b74b0 / 0x001b75e0 (10 calls / 10 stages): smooth sinusoidal camera focal zoom toward V[1] (-1=default) over V[2] frames.
                {
                    _timedHooks.RemoveAll(t => t.Kind == TimedHookKind.CameraFocalZoom);
                    float targetFocal = v1 == -1 ? DefaultCameraFocalLength : v1;
                    int frames = Math.Max(0, v2);
                    if (frames <= 0)
                    {
                        CameraFocalLength = targetFocal;
                    }
                    else
                    {
                        _timedHooks.Add(new TimedHookTask
                        {
                            Kind = TimedHookKind.CameraFocalZoom,
                            HookId = 2122,
                            RemainingFrames = frames,
                            TotalFrames = frames,
                            Value0 = CameraFocalLength,
                            Target0 = targetFocal,
                        });
                    }
                }
                break;
            case 2124:
                // SCUS_972.03 0x001b78f0 -> 0x0013b4f0 (11 calls / 11 stages): cancel active field tool & play dismiss SFX 0x4015.
                ActiveFieldToolsCleared = true;
                RadarActive = false;
                context.Host.PlaySound(new WildArmsSound(0, 0x4015, 127, 0));
                break;
            case 2126:
                // SCUS_972.03 0x001b7950 / 0x001b7a80 (10 calls / 10 stages): smooth sinusoidal camera target glide toward actor V[1] over V[2] frames.
                {
                    _timedHooks.RemoveAll(t => t.Kind is TimedHookKind.CameraTargetGlide or TimedHookKind.CameraTargetEasePlayer);
                    int aid = ResolveHookActorSlot(v1);
                    if (aid >= 0 && aid < _actorPositions.Length)
                    {
                        var dst = _actorPositions[aid];
                        int frames = Math.Max(0, v2);
                        if (frames <= 0)
                        {
                            CameraTarget = dst;
                            context.Host.SetCameraPoint(true, (int)MathF.Round(dst.X), (int)MathF.Round(dst.Y), (int)MathF.Round(dst.Z), 0);
                        }
                        else
                        {
                            _timedHooks.Add(new TimedHookTask
                            {
                                Kind = TimedHookKind.CameraTargetGlide,
                                HookId = 2126,
                                ActorId = aid,
                                RemainingFrames = frames,
                                TotalFrames = frames,
                                Value0 = CameraTarget.X,
                                Value1 = CameraTarget.Y,
                                Value2 = CameraTarget.Z,
                                Target0 = dst.X,
                                Target1 = dst.Y,
                                Target2 = dst.Z,
                            });
                        }
                    }
                }
                break;
            case 2127:
                // SCUS_972.03 0x001b7b50 / 0x001b7be0 (10 calls / 10 stages): exponential ease-back (d -= d / 12) of camera target to player.
                {
                    _timedHooks.RemoveAll(t => t.Kind is TimedHookKind.CameraTargetGlide or TimedHookKind.CameraTargetEasePlayer);
                    var p = _actorPositions[0];
                    _timedHooks.Add(new TimedHookTask
                    {
                        Kind = TimedHookKind.CameraTargetEasePlayer,
                        HookId = 2127,
                        RemainingFrames = 48,
                        TotalFrames = 48,
                        Value0 = CameraTarget.X - p.X,
                        Value1 = CameraTarget.Y - (p.Y - 80f),
                        Value2 = CameraTarget.Z - p.Z,
                    });
                }
                break;
            case 2134:
                // SCUS_972.03 0x001b8dd0 / 0x001b9080 (12 calls / 12 stages): timed actor RGB tint interpolation (V[1]=actor, V[2..4]=RGB, V[5]=frames).
                {
                    int aid = ResolveHookActorSlot(v1);
                    if (aid < 0 || aid >= _actorTints.Length) break;
                    if (aid > 0 && !_actorVisible[aid])
                    {
                        if (context.Variables.Count > 0) context.Variables[0] = -3;
                        break;
                    }
                    var cur = _actorTints[aid];
                    int tr = v2 == -1 ? cur.R : v2;
                    int tg = v3 == -1 ? cur.G : v3;
                    int tb = v4 == -1 ? cur.B : v4;
                    if (v5 <= 0)
                    {
                        _actorTints[aid] = (tr, tg, tb);
                        context.Host.SetActorTint(v1, tr, tg, tb);
                    }
                    else
                    {
                        _timedHooks.RemoveAll(t => t.Kind == TimedHookKind.ActorTintFade && t.ActorId == v1);
                        _timedHooks.Add(new TimedHookTask
                        {
                            Kind = TimedHookKind.ActorTintFade,
                            HookId = 2134,
                            ActorId = v1,
                            RemainingFrames = v5,
                            TotalFrames = v5,
                            Value0 = cur.R,
                            Value1 = cur.G,
                            Value2 = cur.B,
                            Target0 = tr,
                            Target1 = tg,
                            Target2 = tb,
                            Delta0 = (tr - cur.R) / (float)v5,
                            Delta1 = (tg - cur.G) / (float)v5,
                            Delta2 = (tb - cur.B) / (float)v5,
                        });
                    }
                }
                break;
            case 2135:
                // SCUS_972.03 0x001b9100 (12 calls / 12 stages): read actor V[1] (or field brightness when V[1]==9999) RGB tint into V[V[2..4]].
                {
                    (int r, int g, int b) rgb;
                    if (v1 == 9999)
                    {
                        rgb = FieldBrightness;
                    }
                    else
                    {
                        int aid = ResolveHookActorSlot(v1);
                        if (aid < 0 || aid >= _actorTints.Length) break;
                        rgb = _actorTints[aid];
                    }
                    int i2 = NormalizeVariableIndex(v2, context.Variables.Count);
                    int i3 = NormalizeVariableIndex(v3, context.Variables.Count);
                    int i4 = NormalizeVariableIndex(v4, context.Variables.Count);
                    if (i2 >= 0) context.Variables[i2] = rgb.r;
                    if (i3 >= 0) context.Variables[i3] = rgb.g;
                    if (i4 >= 0) context.Variables[i4] = rgb.b;
                }
                break;
            case 2140:
            case 2163:
            case 2169:
                // SCUS_972.03 0x001ba6f0 / 0x001c32a0 / 0x001c3880 (19 combined calls): dismiss/clear active field tools & projectiles.
                ActiveFieldToolsCleared = true;
                RadarActive = false;
                break;
            case 2152:
                // SCUS_972.03 0x001c0940 / 0x001c0ad0 (10 calls / 10 stages): timed actor Y-bounce/gravity drop, gating Flag 0x575 (1397).
                {
                    int aid = ResolveHookActorSlot(v1);
                    if (aid < 0 || aid >= _actorPositions.Length) break;
                    if (aid > 0 && !_actorVisible[aid])
                    {
                        if (context.Variables.Count > 0) context.Variables[0] = -3;
                        break;
                    }
                    if (context.Host.GetGameValue(0x575) != 0) break;
                    context.Host.SetGameValue(0x575, 1);
                    int frames = Math.Max(1, v2 > 0 ? v2 : 16);
                    _timedHooks.Add(new TimedHookTask
                    {
                        Kind = TimedHookKind.ActorBounceDrop,
                        HookId = 2152,
                        ActorId = aid,
                        RemainingFrames = frames,
                        TotalFrames = frames,
                        ElapsedFrames = 0,
                    });
                }
                break;
            case 2154:
                // SCUS_972.03 0x001c1200 / 0x001c1320 (12 calls / 12 stages): fade actor V[1] alpha out (-4/frame) and hide/despawn, gating Flag 0x575/0x576 (1397/1398).
                {
                    int aid = ResolveHookActorSlot(v1);
                    if (aid < 0 || aid >= _actorAlphas.Length) break;
                    if (aid > 0 && !_actorVisible[aid])
                    {
                        if (context.Variables.Count > 0) context.Variables[0] = -3;
                        break;
                    }
                    if (context.Host.GetGameValue(0x575) != 0 || context.Host.GetGameValue(0x576) != 0) break;
                    context.Host.SetGameValue(0x575, 1);
                    int startAlpha = Math.Clamp(_actorAlphas[aid], 4, 255);
                    _timedHooks.Add(new TimedHookTask
                    {
                        Kind = TimedHookKind.ActorFadeDespawn,
                        HookId = 2154,
                        ActorId = v1,
                        Value0 = startAlpha,
                        RemainingFrames = (startAlpha + 3) / 4,
                        TotalFrames = (startAlpha + 3) / 4,
                    });
                }
                break;
            case 2157:
                // SCUS_972.03 0x001c1dd0 (12 calls / 12 stages): set (V[4]==0) or clear (V[4]==1) bit (1 << V[3]) on actor V[1] flag word V[2] (0..3).
                {
                    int aid = ResolveHookActorSlot(v1);
                    if (aid < 0 || aid >= 128) break;
                    if (aid > 0 && !_actorVisible[aid])
                    {
                        if (context.Variables.Count > 0) context.Variables[0] = -3;
                        break;
                    }
                    if (v2 >= 0 && v2 < 4 && v3 >= 0 && v3 < 16)
                    {
                        ushort mask = (ushort)(1 << v3);
                        ushort cur = unchecked((ushort)_actorFlagWords[aid, v2]);
                        ushort next = v4 == 0 ? (ushort)(cur | mask) : (v4 == 1 ? (ushort)(cur & ~mask) : cur);
                        _actorFlagWords[aid, v2] = unchecked((short)next);
                    }
                }
                break;
            case 2158:
                // SCUS_972.03 0x001c1fb0: set/clear party actor V[1] flag byte +0x160 bit 1 (0x02) from V[2] != 0.
                if (v1 >= 0 && v1 < _partyFlagBit1.Length)
                    _partyFlagBit1[v1] = v2 != 0;
                break;
            case 2161:
                // SCUS_972.03 0x001c2960 (6 calls / 6 stages): read camera rotation (rx, ry, rz) in PS2 angle units (2048/PI) into V[V[1..3]].
                {
                    const float radToPs2 = 2048f / MathF.PI;
                    int i1 = NormalizeVariableIndex(v1, context.Variables.Count);
                    int i2 = NormalizeVariableIndex(v2, context.Variables.Count);
                    int i3 = NormalizeVariableIndex(v3, context.Variables.Count);
                    if (i1 >= 0) context.Variables[i1] = (int)(CameraRotationRad.X * radToPs2);
                    if (i2 >= 0) context.Variables[i2] = (int)(CameraRotationRad.Y * radToPs2);
                    if (i3 >= 0) context.Variables[i3] = (int)(CameraRotationRad.Z * radToPs2);
                }
                break;
            case 2164:
                // SCUS_972.03 0x001c32c0 -> 0x001a0fe0: stop active stage SFX channels.
                context.Host.StopSound(new WildArmsSound(0, 0, 0, 0));
                break;
            case 2005:
                // SCUS_972.03 0x001a4750: hide/show field display (a1 != 0 hides).
                FieldDisplayHidden = v1 != 0;
                break;
            case 2021:
                // SCUS_972.03 0x001a5fc0: field camera block (pitch, yaw, roll, distance, focal, frames).
                if (v5 is not (-1 or -2)) CameraFocalLength = v5;
                break;
            case 2045:
                // SCUS_972.03 0x001a89c0: query player (-2) or actor V[1]'s PS2 position into V[12..14] and status into V[0].
                if (context.Variables.Count > 14)
                {
                    int aid = v1 == -2 ? 0 : ResolveHookActorSlot(v1);
                    if (aid >= 0 && aid < _actorPositions.Length && (aid == 0 || _actorVisible[aid]))
                    {
                        var p = _actorPositions[aid];
                        context.Variables[12] = (int)MathF.Round(p.X);
                        context.Variables[13] = (int)MathF.Round(p.Y);
                        context.Variables[14] = (int)MathF.Round(p.Z);
                        context.Variables[0] = 1;
                    }
                    else
                    {
                        context.Variables[0] = 0;
                    }
                }
                break;
            case 2048:
                // SCUS_972.03 0x001a9100: place-name picture caption ID V[1].
                LastPlaceNamePicture = v1;
                break;
            case 2050:
                // SCUS_972.03 0x001a94e0 (68 calls): aim camera target at actor V[1] (-1=player) + offset (V[2], V[3], V[4]) over V[5] frames.
                {
                    int aid = ResolveHookActorSlot(v1);
                    if (aid >= 0 && aid < _actorPositions.Length)
                    {
                        var p = _actorPositions[aid];
                        CameraTarget = (p.X + v2, p.Y + v3, p.Z + v4);
                        context.Host.SetCameraPoint(true, (int)MathF.Round(CameraTarget.X), (int)MathF.Round(CameraTarget.Y), (int)MathF.Round(CameraTarget.Z), Math.Max(0, v5));
                    }
                }
                break;
            case 2104:
                // SCUS_972.03 0x001b42a0: stage sky backdrop picture ID V[1].
                if (v1 >= 0) LastSkyBackdropPicture = v1;
                break;
            case 2007:
            case 2008:
            case 2009:
            case 2010:
                // SCUS_972.03 0x001a4980 / 0x001a4aa0 / 0x001a4c10 / 0x001a4d60: timed camera orbit/parameter curve interpolation over V[2] frames.
                _timedHooks.Add(new TimedHookTask
                {
                    Kind = TimedHookKind.BackgroundVisualEffect,
                    HookId = hook,
                    RemainingFrames = Math.Max(1, v2 > 0 ? v2 : 16),
                    TotalFrames = Math.Max(1, v2 > 0 ? v2 : 16),
                    Value0 = v1,
                    Target0 = v3,
                });
                break;
            case 2011:
                // SCUS_972.03 0x001a4eb0 / 0x001a5010: smooth CameraFocalLength interpolation toward V[1] over max(1, V[2]) frames.
                {
                    _timedHooks.RemoveAll(t => t.Kind == TimedHookKind.CameraFocalZoom);
                    int frames = Math.Max(1, v2);
                    _timedHooks.Add(new TimedHookTask
                    {
                        Kind = TimedHookKind.CameraFocalZoom,
                        HookId = 2011,
                        RemainingFrames = frames,
                        TotalFrames = frames,
                        Value0 = CameraFocalLength,
                        Target0 = v1,
                    });
                }
                break;
            case 2018:
                // SCUS_972.03 0x001a56a0 / 0x001a57e0: rotate actor V[1] around axis V[2] (0..2) to angle V[5]*PI/2048 over max(1, V[4]) frames.
                {
                    int aid = ResolveHookActorSlot(v1);
                    if (v2 < 0 || v2 > 2)
                    {
                        if (context.Variables.Count > 0) context.Variables[0] = -2;
                        break;
                    }
                    if (aid >= 0 && aid < _actorEulerRad.Length)
                    {
                        var euler = _actorEulerRad[aid];
                        float cur = v2 == 0 ? euler.X : (v2 == 1 ? euler.Y : euler.Z);
                        float target = v5 * MathF.PI / 2048f;
                        int frames = Math.Max(1, v4);
                        _timedHooks.Add(new TimedHookTask
                        {
                            Kind = TimedHookKind.ActorAxisRotate,
                            HookId = 2018,
                            ActorId = aid,
                            Axis = v2,
                            RemainingFrames = frames,
                            TotalFrames = frames,
                            Delta0 = (target - cur) / frames,
                            Target0 = target,
                        });
                    }
                }
                break;
            case 2027:
                // SCUS_972.03 0x001a6ce0 / 0x001a6e90: interpolate directional light vector (V[1..3] -> V[4..6], -1=current) over V[7] frames.
                {
                    int v7 = context.Variables.Count > 7 ? context.Variables[7] : 1;
                    int frames = Math.Max(1, v7);
                    float sx = v1 == -1 ? LightDirection.X : v1;
                    float sy = v2 == -1 ? LightDirection.Y : v2;
                    float sz = v3 == -1 ? LightDirection.Z : v3;
                    float tx = v4 == -1 ? LightDirection.X : v4;
                    float ty = v5 == -1 ? LightDirection.Y : v5;
                    float tz = v6 == -1 ? LightDirection.Z : v6;
                    _timedHooks.RemoveAll(t => t.Kind == TimedHookKind.LightVectorFade);
                    _timedHooks.Add(new TimedHookTask
                    {
                        Kind = TimedHookKind.LightVectorFade,
                        HookId = 2027,
                        RemainingFrames = frames,
                        TotalFrames = frames,
                        ElapsedFrames = 0,
                        Value0 = sx,
                        Value1 = sy,
                        Value2 = sz,
                        Target0 = tx,
                        Target1 = ty,
                        Target2 = tz,
                    });
                }
                break;
            case 2028:
                // SCUS_972.03 0x001a6ed0 / 0x001a7090: interpolate directional light RGB (V[1..3] -> V[4..6], -1=current) over V[7] frames.
                {
                    int v7 = context.Variables.Count > 7 ? context.Variables[7] : 1;
                    int frames = Math.Max(1, v7);
                    int sr = v1 == -1 ? LightColor.R : v1;
                    int sg = v2 == -1 ? LightColor.G : v2;
                    int sb = v3 == -1 ? LightColor.B : v3;
                    int tr = v4 == -1 ? LightColor.R : v4;
                    int tg = v5 == -1 ? LightColor.G : v5;
                    int tb = v6 == -1 ? LightColor.B : v6;
                    _timedHooks.RemoveAll(t => t.Kind == TimedHookKind.LightColorFade);
                    _timedHooks.Add(new TimedHookTask
                    {
                        Kind = TimedHookKind.LightColorFade,
                        HookId = 2028,
                        RemainingFrames = frames,
                        TotalFrames = frames,
                        ElapsedFrames = 0,
                        Value0 = sr,
                        Value1 = sg,
                        Value2 = sb,
                        Target0 = tr,
                        Target1 = tg,
                        Target2 = tb,
                    });
                }
                break;
            case 2034:
            case 2036:
            case 2097:
            case 2111:
                // SCUS_972.03 0x001a7590 / 0x001a7dd0 / 0x001b15d0 / 0x001b54b0: ambient weather/climb/viewport background visual controllers.
                //
                // Retail runs each of these as a hook-state pool slot (0x005CC550): the init routine
                // frees the slot of any earlier instance of the same hook id (0x001a3be0) and
                // allocates a fresh one (0x001a3c50), and the tick routine runs every frame until
                // the hook deregisters itself. A second call therefore *replaces* the hook rather
                // than stacking a second timer, and 2034/2097 never end on their own.
                {
                    int aid = ResolveHookActorSlot(v1);
                    int arg1 = v1;
                    int arg2 = v2;
                    if (hook == 2111)
                    {
                        // SCUS_972.03 0x001b54b0: V[1] is a viewport selector clamped to 0..2 (the
                        // retail init writes 0 back when V[1] is negative or >= 3), and V[2] is the
                        // step the countdown takes each frame. When the clamped selector is 1 the
                        // retail init leaves the slot unregistered (0x001b55b4: beq v1,v0 -> skip),
                        // so the hook never runs at all.
                        arg1 = v1 < 0 || v1 >= 3 ? 0 : v1;
                        if (context.Variables.Count > 1) context.Variables[1] = arg1;
                    }
                    RetailHookSlot slot = InstallRetailHook(hook, aid, persistent: hook is 2034 or 2097, limit: 0);
                    slot.Arg0 = arg1;
                    slot.Arg1 = arg2;
                    // SCUS_972.03 0x001a7e20: hook 2036's tick ramps a colour curve and clears the
                    // slot once its own counter reaches 48 frames; 2034 and 2097 never clear it.
                    slot.Limit = hook == 2036 ? 48 : 0;
                    if (hook == 2111)
                    {
                        // The retail init seeds the slot's countdown with 128 (0x001b54f0) and the
                        // tick subtracts V[2] from it each frame, releasing the slot when it reaches
                        // zero or below (0x001b5874 / 0x001b5888).
                        slot.Countdown = 128;
                        slot.CountdownStep = arg2;
                        slot.CountdownStopAtZero = true;
                        if (arg1 == 1)
                        {
                            // Retail never registers this hook when the selector is 1.
                            ReleaseRetailHook(slot);
                            break;
                        }
                    }
                    _timedHooks.RemoveAll(t => (t.Kind == TimedHookKind.BackgroundVisualEffect || t.Kind == TimedHookKind.RetailPersistentHook) && t.HookId == hook);
                    _timedHooks.Add(new TimedHookTask
                    {
                        Kind = TimedHookKind.RetailPersistentHook,
                        HookId = hook,
                        RemainingFrames = 30,
                        TotalFrames = 30,
                        Value0 = arg1,
                        Value1 = arg2,
                    });
                }
                break;
            case 2058:
            case 2146:
                // SCUS_972.03 0x001aa210 / 0x001ba930: timed linear/spline actor translation (V[1]=actor, V[2..4]=target/delta, V[5]=frames).
                {
                    int aid = ResolveHookActorSlot(v1);
                    if (aid >= 0 && aid < _actorPositions.Length)
                    {
                        var cur = _actorPositions[aid];
                        float tx = v2 == -1 ? cur.X : v2;
                        float ty = v3 == -1 ? cur.Y : v3;
                        float tz = v4 == -1 ? cur.Z : v4;
                        int frames = Math.Max(0, v5);
                        if (frames <= 0)
                        {
                            _actorPositions[aid] = (tx, ty, tz);
                            context.Host.MoveActor(aid, new WildArmsMove((int)MathF.Round(tx), (int)MathF.Round(tz), (int)MathF.Round(ty), 0, false));
                        }
                        else
                        {
                            _timedHooks.Add(new TimedHookTask
                            {
                                Kind = TimedHookKind.ActorLinearMove,
                                HookId = hook,
                                ActorId = aid,
                                RemainingFrames = frames,
                                TotalFrames = frames,
                                ElapsedFrames = 0,
                                Value0 = cur.X,
                                Value1 = cur.Y,
                                Value2 = cur.Z,
                                Target0 = tx,
                                Target1 = ty,
                                Target2 = tz,
                            });
                        }
                    }
                }
                break;
            case 2059:
            case 2151:
                // SCUS_972.03 0x001aa6a0 / 0x001bfd00: timed actor docking/approach (actor V[1] moves to actor V[2]'s position over 16 frames).
                {
                    int srcAid = ResolveHookActorSlot(v1);
                    int dstAid = ResolveHookActorSlot(v2);
                    if (srcAid >= 0 && srcAid < _actorPositions.Length && dstAid >= 0 && dstAid < _actorPositions.Length)
                    {
                        var cur = _actorPositions[srcAid];
                        var dst = _actorPositions[dstAid];
                        _timedHooks.Add(new TimedHookTask
                        {
                            Kind = TimedHookKind.ActorLinearMove,
                            HookId = hook,
                            ActorId = srcAid,
                            RemainingFrames = 16,
                            TotalFrames = 16,
                            ElapsedFrames = 0,
                            Value0 = cur.X,
                            Value1 = cur.Y,
                            Value2 = cur.Z,
                            Target0 = dst.X,
                            Target1 = dst.Y,
                            Target2 = dst.Z,
                        });
                    }
                }
                break;
            case 2067:
                // SCUS_972.03 0x001ab480 (8 calls / 8 stages): write 9 shorts V[2..10] into actor V[1]'s trigger/collision box.
                {
                    int aid = ResolveHookActorSlot(v1);
                    if (aid >= 0 && aid < 128)
                    {
                        for (int k = 0; k < 9 && k + 2 < context.Variables.Count; k++)
                            _actorTriggerBoxes[aid, k] = (short)context.Variables[k + 2];
                    }
                }
                break;
            case 2071:
            case 2074:
            case 2075:
            case 2150:
                // SCUS_972.03 0x001ac3b0 / 0x001acd60 / 0x001ad740 / 0x001bbf10:
                // dungeon puzzle/orbital/pushable/switch timed controllers on actor V[1].
                //
                // Retail gives each of these one hook-state pool slot (0x005CC550). Issuing the
                // hook again frees the earlier slot of the same id (0x001a3be0) before allocating
                // the new one (0x001a3c50), so the hook is replaced, not duplicated. 2071 and 2150
                // never deregister themselves; 2074 and 2075 end by clearing the slot.
                {
                    int aid = ResolveHookActorSlot(v1);
                    // SCUS_972.03 0x001AC580: hook 2071's tick releases its own slot once its
                    // countdown falls below zero, so it is not persistent; hook 2150 never clears
                    // its slot and stays live until a later call replaces it.
                    RetailHookSlot slot = InstallRetailHook(hook, aid, persistent: hook is 2150, limit: 0);
                    slot.Arg0 = v1;
                    slot.Arg1 = v2;
                    slot.Arg2 = v3;
                    slot.Arg3 = v4;
                    slot.Arg4 = v5;
                    slot.Arg5 = v6;
                    if (hook == 2071)
                    {
                        // SCUS_972.03 0x001AC574: the tick keeps its own countdown in the slot at
                        // +0x08, which the init seeds with V[2], and decrements it every frame. When
                        // it falls below zero the tick calls 0x001A3BE0 and the hook leaves the pool,
                        // so the hook runs for V[2] + 1 frames.
                        slot.Countdown = v2;
                        slot.CountdownStep = 1;
                        slot.CountdownStopAtZero = false;
                    }
                    if (hook == 2075)
                    {
                        // SCUS_972.03 0x001ad740: the init copies V[2], V[3], V[4] and V[5] into the
                        // slot as *bytes*, so only their low eight bits are kept.
                        slot.Arg1 = (byte)v2;
                        slot.Arg2 = (byte)v3;
                        slot.Arg3 = (byte)v4;
                        slot.Arg4 = (byte)v5;
                    }
                    else if (hook == 2071)
                    {
                        // SCUS_972.03 0x001ac488: the init stores V[2] twice, once as the raw word
                        // (slot+0x08) and once divided by pi as a float (slot+0x04) -- the retail
                        // build is lui 0x4049 / ori 0x0fdb, which is 3.14159274f.
                        slot.Arg1 = v2;
                        slot.Value0 = v2 / MathF.PI;
                    }
                    else if (hook == 2074)
                    {
                        // SCUS_972.03 0x001acd8c: the init marks the actor's own state word with 5.
                        slot.Arg1 = v2;
                    }
                    else if (hook == 2150)
                    {
                        // SCUS_972.03 0x001bbf10: the init copies V[1], V[2], V[5], V[6], V[7], V[9]
                        // and V[10] into the slot, and V[3] and V[4] as floats.
                        slot.Arg0 = v1;
                        slot.Arg1 = v2;
                        slot.Arg2 = v3;
                        slot.Arg3 = v4;
                        slot.Arg4 = v5;
                        slot.Arg5 = v6;
                    }
                    _timedHooks.RemoveAll(t => (t.Kind == TimedHookKind.BackgroundVisualEffect || t.Kind == TimedHookKind.RetailPersistentHook) && t.HookId == hook);
                    _timedHooks.Add(new TimedHookTask
                    {
                        Kind = TimedHookKind.RetailPersistentHook,
                        HookId = hook,
                        ActorId = aid,
                        RemainingFrames = Math.Max(1, v3 > 0 ? v3 : 16),
                        TotalFrames = Math.Max(1, v3 > 0 ? v3 : 16),
                        Value0 = v2,
                    });
                }
                break;
            case 2153:
            case 2156:
                // SCUS_972.03 0x001c0c80..0x001c1180 & 0x001c1680..0x001c1d94:
                // visible actor gate (-3 if hidden) + Flag[1397] (0x575) / Flag[1398] (0x576) mutual-exclusion gate.
                {
                    int aid = ResolveHookActorSlot(v1);
                    if (aid < 0 || aid >= _actorVisible.Length) break;
                    if (aid > 0 && !_actorVisible[aid])
                    {
                        if (context.Variables.Count > 0) context.Variables[0] = -3;
                        break;
                    }
                    if (context.Host.GetGameValue(0x575) != 0 || context.Host.GetGameValue(0x576) != 0) break;
                    context.Host.SetGameValue(0x575, 1);
                    _timedHooks.Add(new TimedHookTask
                    {
                        Kind = TimedHookKind.BackgroundVisualEffect,
                        HookId = hook,
                        ActorId = aid,
                        RemainingFrames = Math.Max(1, v3 > 0 ? v3 : 16),
                        TotalFrames = Math.Max(1, v3 > 0 ? v3 : 16),
                        Value0 = v2,
                    });
                }
                break;
            case 2072:
                // SCUS_972.03 0x001ac7c0 (31 calls / 31 stages): write actor V[1]'s world position (X, Y, Z) into V[V[2..4]].
                {
                    int aid = v1 < 0 ? Math.Abs(v1) : ResolveHookActorSlot(v1);
                    if (aid < 0 || aid >= _actorPositions.Length)
                    {
                        if (context.Variables.Count > 0) context.Variables[0] = -1;
                        break;
                    }
                    var pos = _actorPositions[aid];
                    int i2 = NormalizeVariableIndex(v2, context.Variables.Count);
                    int i3 = NormalizeVariableIndex(v3, context.Variables.Count);
                    int i4 = NormalizeVariableIndex(v4, context.Variables.Count);
                    if (i2 >= 0) context.Variables[i2] = (int)MathF.Round(pos.X);
                    if (i3 >= 0) context.Variables[i3] = (int)MathF.Round(pos.Y);
                    if (i4 >= 0) context.Variables[i4] = (int)MathF.Round(pos.Z);
                }
                break;
            case 2076:
                // SCUS_972.03 0x001ae150 / 0x001ae700 (10 calls / 10 stages): parabolic player jump arc to (V[2], V[3], V[4]), peak V[5], over V[6] frames.
                {
                    var p0 = _actorPositions[0];
                    int frames = Math.Max(1, v6 > 0 ? v6 : 20);
                    float peak = v5 != 0 ? v5 : 60f;
                    _timedHooks.RemoveAll(t => t.Kind == TimedHookKind.PlayerJumpArc);
                    _timedHooks.Add(new TimedHookTask
                    {
                        Kind = TimedHookKind.PlayerJumpArc,
                        HookId = 2076,
                        ActorId = 0,
                        RemainingFrames = frames,
                        TotalFrames = frames,
                        ElapsedFrames = 0,
                        Value0 = p0.X,
                        Value1 = p0.Y,
                        Value2 = p0.Z,
                        Target0 = v2,
                        Target1 = v3,
                        Target2 = v4,
                        Delta0 = peak,
                    });
                }
                break;
            case 2079:
            case 2159:
            case 2162:
                // SCUS_972.03 0x001af180 / 0x001c2050 / 0x001c2bc0: screen-space flash/blur/color-wash pulse (V[1..4]==-1 cancels).
                if (v1 == -1 && v2 == -1 && v3 == -1 && v4 == -1)
                {
                    _timedHooks.RemoveAll(t => t.Kind == TimedHookKind.ScreenVignette && t.HookId == hook);
                    var cleared = new WildArmsScreenOverlay(0, 0, 0, 0, 0);
                    ActiveScreenOverlay = cleared;
                    context.Host.SetScreenOverlay(cleared);
                }
                else
                {
                    _timedHooks.RemoveAll(t => t.Kind == TimedHookKind.ScreenVignette && t.HookId == hook);
                    int fadeIn = Math.Max(1, v1 > 0 ? v1 : 8);
                    int hold = Math.Max(0, v2);
                    int fadeOut = Math.Max(1, v3 > 0 ? v3 : 8);
                    _timedHooks.Add(new TimedHookTask
                    {
                        Kind = TimedHookKind.ScreenVignette,
                        HookId = hook,
                        Phase = 1,
                        TotalFrames = fadeIn,
                        ElapsedFrames = 0,
                        HoldFrames = hold,
                        FadeOutFrames = fadeOut,
                        RemainingFrames = fadeIn + hold + fadeOut,
                    });
                }
                break;
            case 2084:
                // SCUS_972.03 0x001b0d30 -> 0x001b0aa0: set actor V[1] per-mesh render flags (bit 0 = V[2]&1, bit 1 = V[3]&1).
                {
                    int aid = ResolveHookActorSlot(v1);
                    if (aid < 0 || aid >= _actorMeshFlags.Length)
                    {
                        if (context.Variables.Count > 0) context.Variables[0] = -1;
                    }
                    else if (aid > 0 && !_actorVisible[aid])
                    {
                        if (context.Variables.Count > 0) context.Variables[0] = -2;
                    }
                    else
                    {
                        _actorMeshFlags[aid] = (byte)((v2 & 1) | ((v3 & 1) << 1));
                    }
                }
                break;
            case 2099:
                // SCUS_972.03 0x001b3360 / 0x001b3680: timed actor vibration/tremor on actor V[1] (amp V[2], frames V[3]).
                {
                    int aid = ResolveHookActorSlot(v1);
                    if (aid >= 0 && aid < _actorPositions.Length)
                    {
                        var p = _actorPositions[aid];
                        int frames = Math.Max(1, v3 > 0 ? v3 : 16);
                        _timedHooks.Add(new TimedHookTask
                        {
                            Kind = TimedHookKind.ActorTremor,
                            HookId = 2099,
                            ActorId = aid,
                            RemainingFrames = frames,
                            TotalFrames = frames,
                            Value0 = p.X,
                            Value1 = p.Y,
                            Value2 = p.Z,
                            Delta0 = v2 > 0 ? v2 : 6f,
                        });
                    }
                }
                break;
            case 2102:
                // SCUS_972.03 0x001b4040: set slice texture V[1] UV scroll offset (V[2]<<4) on U (V[3]!=1) or V (V[3]==1).
                if (v1 >= 0 && v1 < _textureUvOffsets.Length)
                {
                    short shifted = unchecked((short)(v2 << 4));
                    var cur = _textureUvOffsets[v1];
                    _textureUvOffsets[v1] = v3 == 1 ? (cur.U, shifted) : (shifted, cur.V);
                }
                break;
            case 2123:
                // SCUS_972.03 0x001b7880 -> 0x001b7690 (11 calls / 11 stages): player interaction/overlap check against actor V[1] -> V[0]=1/0.
                if (context.Variables.Count > 0)
                {
                    int aid = ResolveHookActorSlot(v1);
                    bool near = false;
                    if (aid > 0 && aid < _actorPositions.Length && _actorVisible[aid])
                    {
                        var p0 = _actorPositions[0];
                        var pa = _actorPositions[aid];
                        float dx = p0.X - pa.X, dy = p0.Y - pa.Y, dz = p0.Z - pa.Z;
                        near = (dx * dx + dy * dy + dz * dz) <= 120f * 120f;
                    }
                    context.Variables[0] = near ? 1 : 0;
                }
                break;
            case 2132:
                // SCUS_972.03 0x001b7e30 (init) / 0x001b7e90 (tick): the delayed event launcher.
                // The init copies V[1] (the event id), V[2] (the delay in frames) and V[3] (the gate
                // register) into the slot. The tick holds the delay while the gate register does not
                // read 1, clears that register when it does, and launches the event through
                // 0x001774a0 once the delay goes negative.
                _timedHooks.Add(new TimedHookTask
                {
                    Kind = TimedHookKind.DelayedEventTrigger,
                    HookId = 2132,
                    ActorId = v1,
                    DelayFrames = Math.Max(0, v2),
                    Phase = v3,
                    RemainingFrames = int.MaxValue,
                    TotalFrames = int.MaxValue,
                });
                break;
            case 2136:
                // SCUS_972.03 0x001b9310: multi-actor puzzle monitor — captures V[1..8] and zeroes V[1..8].
                for (int k = 0; k < 8 && k + 1 < context.Variables.Count; k++)
                {
                    _puzzleMonitorActors[k] = (short)context.Variables[k + 1];
                    context.Variables[k + 1] = 0;
                }
                break;
            case 2137:
                // SCUS_972.03 0x001ba3d0 / 0x001ba570: timed actor 3-axis scale interpolation (V[1]=actor, V[2..4]/1000, V[5]=frames).
                {
                    int aid = ResolveHookActorSlot(v1);
                    if (aid >= 0 && aid < _actorScales.Length)
                    {
                        var cur = _actorScales[aid];
                        int tx = (int)MathF.Round(v2 * 4096f / 1000f);
                        int ty = (int)MathF.Round(v3 * 4096f / 1000f);
                        int tz = (int)MathF.Round(v4 * 4096f / 1000f);
                        if (v5 <= 0)
                        {
                            _actorScales[aid] = (tx, ty, tz);
                            context.Host.ScaleActor(aid, tx, ty, tz);
                        }
                        else
                        {
                            _timedHooks.RemoveAll(t => t.Kind == TimedHookKind.ActorScaleFade && t.ActorId == aid);
                            _timedHooks.Add(new TimedHookTask
                            {
                                Kind = TimedHookKind.ActorScaleFade,
                                HookId = 2137,
                                ActorId = aid,
                                RemainingFrames = v5,
                                TotalFrames = v5,
                                Value0 = cur.X,
                                Value1 = cur.Y,
                                Value2 = cur.Z,
                                Target0 = tx,
                                Target1 = ty,
                                Target2 = tz,
                                Delta0 = (tx - cur.X) / (float)v5,
                                Delta1 = (ty - cur.Y) / (float)v5,
                                Delta2 = (tz - cur.Z) / (float)v5,
                            });
                        }
                    }
                }
                break;
            case 2138:
                // SCUS_972.03 0x001ba5e0 -> 0x00177a00: player proximity check against actor V[1] -> V[0]=1/0.
                if (context.Variables.Count > 0)
                {
                    int aid = ResolveHookActorSlot(v1);
                    bool near = false;
                    if (aid > 0 && aid < _actorPositions.Length && _actorVisible[aid])
                    {
                        var p0 = _actorPositions[0];
                        var pa = _actorPositions[aid];
                        float dx = p0.X - pa.X, dy = p0.Y - pa.Y, dz = p0.Z - pa.Z;
                        near = (dx * dx + dy * dy + dz * dz) <= 160f * 160f;
                    }
                    context.Variables[0] = near ? 1 : 0;
                }
                break;
            case 2143:
                // SCUS_972.03 0x001ba8b0 -> 0x00172a90 / 0x00184880: reset transient stage/event visual overlays and tool locks.
                ActiveScreenOverlay = null;
                CameraShakeFrames = 0;
                ActiveFieldToolsCleared = true;
                break;
            case 2144:
                // SCUS_972.03 0x001ba8e0 -> 0x002ac3c0: start stream/BGM cue indexed by V[1] (table 0x2F2C80).
                ActiveStreamCueId = v1;
                StreamCueActive = true;
                context.Host.PlaySound(new WildArmsSound(1, v1, 127, 0));
                break;
            case 2145:
                // SCUS_972.03 0x001ba910 -> 0x002ac5c0: fade/stop active stream cue.
                StreamCueActive = false;
                context.Host.StopSound(new WildArmsSound(1, Math.Max(0, ActiveStreamCueId), 0, 16));
                break;
            case 2147:
                // SCUS_972.03 0x001bafc0 / 0x001bb170: timed actor blink/flicker alpha effect on actor V[1].
                {
                    int aid = ResolveHookActorSlot(v1);
                    if (aid >= 0 && aid < _actorAlphas.Length)
                    {
                        int frames = Math.Max(2, v2 > 0 ? v2 : 24);
                        _timedHooks.Add(new TimedHookTask
                        {
                            Kind = TimedHookKind.ActorBlink,
                            HookId = 2147,
                            ActorId = v1,
                            RemainingFrames = frames,
                            TotalFrames = frames,
                            Value0 = _actorAlphas[aid],
                        });
                    }
                }
                break;
            case 2155:
                // SCUS_972.03 0x001c1440 / 0x001c15b0: play one-shot animation V[2] on stage actor V[1], gating Flag 0x575 (1397).
                {
                    int aid = ResolveHookActorSlot(v1);
                    if (aid < 0 || aid >= _actorAnims.Length) break;
                    if (aid > 0 && !_actorVisible[aid])
                    {
                        if (context.Variables.Count > 0) context.Variables[0] = -3;
                        break;
                    }
                    if (context.Host.GetGameValue(0x575) != 0 || context.Host.GetGameValue(0x576) != 0) break;
                    int prevAnim = _actorAnims[aid];
                    _actorAnims[aid] = v2;
                    context.Host.SetGameValue(0x575, 1);
                    var anim = new WildArmsActorAnimation((short)v1, (short)v2, 5);
                    LastActorAnimation = anim;
                    context.Host.PlayActorAnimation(anim);
                    _timedHooks.Add(new TimedHookTask
                    {
                        Kind = TimedHookKind.ActorOneShotAnim,
                        HookId = 2155,
                        ActorId = v1,
                        Phase = prevAnim,
                        RemainingFrames = 16,
                        TotalFrames = 16,
                    });
                }
                break;
            case 2105:
                // SCUS_972.03 0x001b4f60: scale actor V[1]'s position (X, Y, Z) by V[2..4]/1000 (>0 multiplies, <0 divides by |V|/1000, -1 unchanged).
                {
                    int aid = ResolveHookActorSlot(v1);
                    if (aid > 0 && aid < _actorPositions.Length)
                    {
                        static float ScaleAxis(float cur, int p) => p == -1 || p == 0 ? cur : (p > 0 ? cur * (p / 1000f) : cur / ((-p) / 1000f));
                        var p = _actorPositions[aid];
                        (float X, float Y, float Z) np = (ScaleAxis(p.X, v2), ScaleAxis(p.Y, v3), ScaleAxis(p.Z, v4));
                        _actorPositions[aid] = np;
                        context.Host.MoveActor(aid, new WildArmsMove((int)MathF.Round(np.X), (int)MathF.Round(np.Z), (int)MathF.Round(np.Y), 0, false));
                    }
                }
                break;
            case 2149:
                // SCUS_972.03 0x001bbbb0 / 0x001bbd40: actor material RGB tint (V[1]=actor, V[2..4]=RGB, V[6]=frames; 0=immediate).
                {
                    int aid = ResolveHookActorSlot(v1);
                    if (aid < 0 || aid >= _actorTints.Length) break;
                    var cur = _actorTints[aid];
                    int tr = v2 == -1 ? cur.R : v2;
                    int tg = v3 == -1 ? cur.G : v3;
                    int tb = v4 == -1 ? cur.B : v4;
                    if (v6 <= 0)
                    {
                        _actorTints[aid] = (tr, tg, tb);
                        context.Host.SetActorTint(v1, tr, tg, tb);
                    }
                    else
                    {
                        _timedHooks.Add(new TimedHookTask
                        {
                            Kind = TimedHookKind.ActorTintFade,
                            HookId = 2149,
                            ActorId = v1,
                            RemainingFrames = v6,
                            TotalFrames = v6,
                            Value0 = cur.R,
                            Value1 = cur.G,
                            Value2 = cur.B,
                            Target0 = tr,
                            Target1 = tg,
                            Target2 = tb,
                            Delta0 = (tr - cur.R) / (float)v6,
                            Delta1 = (tg - cur.G) / (float)v6,
                            Delta2 = (tb - cur.B) / (float)v6,
                        });
                    }
                }
                break;
            case 2160:
                // SCUS_972.03 0x001c23c0 / 0x001c25d0: attach/track child actor V[1] to parent V[2] joint/slot V[3].
                context.Host.AttachActor(v1, v2, v3);
                break;
            case 2165:
                // SCUS_972.03 0x001c32e0: set/clear stage actor V[1] flag byte +0x160 bit 1 (0x02) from V[2] != 0.
                {
                    int aid = ResolveHookActorSlot(v1);
                    if (aid < 0 || aid >= _actorFlagBit1.Length) break;
                    if (aid > 0 && !_actorVisible[aid])
                    {
                        if (context.Variables.Count > 0) context.Variables[0] = -3;
                        break;
                    }
                    _actorFlagBit1[aid] = v2 != 0;
                }
                break;
            case 2166:
                // SCUS_972.03 0x001c3380: set stage actor V[1] parameter +0x0A to (short)V[2].
                {
                    int aid = ResolveHookActorSlot(v1);
                    if (aid < 0 || aid >= _actorExtraParam.Length) break;
                    if (aid > 0 && !_actorVisible[aid])
                    {
                        if (context.Variables.Count > 0) context.Variables[0] = -3;
                        break;
                    }
                    _actorExtraParam[aid] = (short)v2;
                }
                break;
            case 2176:
                // SCUS_972.03 0x001c3b80: query global stage status word (-0x7E68($gp)) into V[0].
                if (context.Variables.Count > 0)
                    context.Variables[0] = GlobalStageStatusWord;
                break;
            case 2170:
                // SCUS_972.03 0x001c38a0 -> 0x00163ff0: restore stage block 1 default PS2 GS fog.
                _timedHooks.RemoveAll(t => t.Kind == TimedHookKind.SceneAmbientFade);
                SceneAmbientColor = DefaultSceneAmbientColor;
                {
                    var def = DefaultSceneAmbientColor;
                    var fog = new WildArmsStageFog(def.Mode != 0 && def.Param > 0, def.R, def.G, def.B, def.Param);
                    LastStageFog = fog;
                    context.Host.SetStageFog(fog);
                }
                break;
            // 2101 dresses an actor in another texture of the slice: Boot Hill's Hobgob Boss (72) shares the
            // Hobgobs' model (slot 20) and wears the red texture 47 through (72, 47, 1). The third value is unread.
            case 2101:
                context.Host.SetActorTexture(v1, v2);
                break;
            case 2087:
                // SCUS_972.03 0x001a8960: scale actor V[1] in thousandths (1000 = 1.0, -1 keeps axis); normalize to 12-bit (4096 = 1.0) for IWildArmsHost.ScaleActor.
                {
                    int aid = ResolveHookActorSlot(v1);
                    (int X, int Y, int Z) cur = aid >= 0 && aid < _actorScales.Length ? _actorScales[aid] : (4096, 4096, 4096);
                    int sx = v2 == -1 ? cur.X : (int)MathF.Round(v2 * 4096f / 1000f);
                    int sy = v3 == -1 ? cur.Y : (int)MathF.Round(v3 * 4096f / 1000f);
                    int sz = v4 == -1 ? cur.Z : (int)MathF.Round(v4 * 4096f / 1000f);
                    if (aid >= 0 && aid < _actorScales.Length) _actorScales[aid] = (sx, sy, sz);
                    context.Host.ScaleActor(v1, sx, sy, sz);
                }
                break;
            case 2070:
                // SCUS_972.03 0x001a7dd0: move actor V[1] to (V[2], V[3], V[4]) over V[5] frames (flags V[6]: 0x7000 relative, -1 keeps axis).
                if ((v6 & 0x7C0) == 0)
                {
                    int aid = ResolveHookActorSlot(v1);
                    if (aid >= 0 && aid < _actorPositions.Length)
                    {
                        bool rel = (v6 & 0x7000) != 0;
                        var cur = _actorPositions[aid];
                        float nx = v2 == -1 ? cur.X : (rel ? cur.X + v2 : v2);
                        float ny = v3 == -1 ? cur.Y : (rel ? cur.Y + v3 : v3);
                        float nz = v4 == -1 ? cur.Z : (rel ? cur.Z + v4 : v4);
                        _actorPositions[aid] = (nx, ny, nz);
                    }
                }
                break;
            // Retail 0x1A82B0 (74 calls): set active party roster (V[1..4]) and field leader (V[1]).
            case 2038:
            {
                _world?.SetScriptPartyRoster(v1, v2, v3, v4);
                int activeCount = (v1 >= 0 ? 1 : 0) + (v2 >= 0 ? 1 : 0) + (v3 >= 0 ? 1 : 0) + (v4 >= 0 ? 1 : 0);
                var roster = new WildArmsPartyRoster(activeCount, v1, v2, v3, v4);
                LastPartyRoster = roster;
                context.Host.SetPartyRoster(roster);
                break;
            }
            // Retail 0x1A88F0 (48 calls): write current map slice (0x664896) into V[1].
            case 2043:
                if (context.Variables.Count > 1 && _world is { MapSlice: >= 0 })
                    context.Variables[1] = _world.MapSlice;
                break;
            // Retail 0x1A8BF0 (34 calls): write active leader (0x6648B0) and 4 party slots (0x6648A0..A3) into V[0..4].
            case 2047:
                if (context.Variables.Count > 4)
                {
                    var (ldr, s0, s1, s2, s3) = _world?.GetScriptPartyRoster() ?? (0, 0, 1, 2, 3);
                    context.Variables[0] = ldr;
                    context.Variables[1] = s0;
                    context.Variables[2] = s1;
                    context.Variables[3] = s2;
                    context.Variables[4] = s3;
                }
                break;
            // Retail 0x1AB270: read clock into V[123].
            case 2063:
                if (context.Variables.Count > 123)
                {
                    DateTime now = DateTime.UtcNow;
                    context.Variables[123] = now.Hour * 100 + now.Minute;
                }
                break;
            // Retail 0x1B52C0 (45 calls): full party rest restoration (HP, MP, Status, Bullets, VIT=100, Luck, ECN).
            case 2106:
                _world?.FullRestoreAtScriptRest(_random);
                break;
            // Retail 0x1B6F90 -> 0x18C710(2) (23 calls): forced Luck re-roll for active party members.
            case 2117:
                _world?.RerollPartyLuck(2, _random);
                break;
            // Retail 0x1B6FC0 (56 calls): write current stage module (0x664894) into V[107].
            case 2118:
                if (context.Variables.Count > 107 && _world is { StageModule: >= 0 })
                    context.Variables[107] = _world.StageModule;
                break;
            // Retail 0x1B6FE0: switch active field leader to V[0] if that Drifter is in the active party.
            case 2119:
                if (context.Variables.Count > 0)
                    _world?.SetActiveLeaderByDrifterId(context.Variables[0], requireInParty: true);
                break;
            // Retail 0x1B7920: V[0] = 1 if mounted on Sandcraft/Lombardia (0x664660 >= 2), else 0.
            case 2125:
                if (context.Variables.Count > 0)
                    context.Variables[0] = _world is { ActiveTransport: >= Wild3Transport.Sandcraft } ? 1 : 0;
                break;
            // Retail 0x1B7CA0 (62 calls): give V[3] copies of item V[1] (force if V[4]!=0), setting V[9]=1 on fit else 0.
            case 2128:
                GiveItemStackFromHook(context, v1, v3, v4 != 0);
                break;
            // Retail 0x1B7D50 (199 calls): play Key Item (0x800C) or normal Item Get (0x800B) fanfare via item Flags1 & 0x40.
            case 2129:
            {
                bool isKeyItem = _itemRecords is not null && v1 >= 0 && v1 < _itemRecords.Count && (_itemRecords[v1].Flags1 & 0x40) != 0;
                context.Host.PlaySound(new WildArmsSound(0, isKeyItem ? 0x800C : 0x800B, 127, 0));
                break;
            }
            // Retail 0x1B7E00 -> 0x172820 (23 calls): advance 50-tick counter V[104] (flag 0x80B), 100-tick modulo V[103] (flag 0x740),
            // and unconditionally advance the retail 8-plot Secret Garden by V[1] ticks (0x001728C0 -> 0x00270E50(V[1])).
            case 2131:
            {
                if (context.Host.GetGameValue(0x80B) != 0 && context.Variables.Count > 104)
                {
                    int next = context.Variables[104] + v1;
                    if (next >= 50)
                    {
                        context.Variables[104] = 50;
                        context.Host.SetGameValue(0x80B, 0);
                    }
                    else context.Variables[104] = next;
                }
                if (context.Host.GetGameValue(0x740) != 0 && context.Variables.Count > 103)
                {
                    int next = context.Variables[103] + v1;
                    if (next >= 100)
                    {
                        context.Variables[103] = next - 100;
                        _world?.AdvanceLegacyGardenOnly();
                    }
                    else context.Variables[103] = next;
                }
                if (v1 > 0)
                    _world?.AdvanceRetailGarden(v1);
                break;
            }
            // Retail 0x1BA640: give V[7] copies of item V[1] (force if V[4]!=0), setting V[9]=1 on fit else 0.
            case 2139:
                GiveItemStackFromHook(context, v1, context.Variables.Count > 7 ? context.Variables[7] : 0, v4 != 0);
                break;
            // Retail 0x1C3A50: switch active field leader directly to V[1].
            case 2174:
                _world?.SetActiveLeaderByDrifterId(v1, requireInParty: false);
                break;
            case 2077:
                if (context.Variables.Count > 3 && context.Variables[1] != 0)
                    context.Host.AttachActor(context.Variables[1], context.Variables[2], context.Variables[3]);
                else
                    context.Host.SetCamera(new WildArmsCamera(0, 0, 0, 0, 0));
                break;
            case 2133:
                // SCUS_972.03 0x001B7F20 (init) / 0x001B8870 (tick): the actor V[1] drifts about a
                // point with a heading drawn from an eight-way table, jittered inside its own band.
                //   V[2] == -1  -> table A: -pi, -2.243995, -1.346397, -0.448799 and their mirrors
                //   0 <= V[2] < 5 -> table B: -1.4, -1.0, -0.6, -0.2 and their mirrors
                //   otherwise     -> pi * (V[2] - 2) / 100
                // The distance (V[3]) and the height (V[4]) are hundredths, and -1 means a random
                // value in the retail ranges 1.5..4.0, 8.0..12.0 and 4.0..8.0 (0x0018FE10).
                {
                    int aid = ResolveHookActorSlot(v1);
                    if (aid < 0 || aid >= _actorPositions.Length) break;
                    // The retail init (SCUS_972.03 0x001B7F20) draws a heading and stores it in the
                    // slot, together with the two per-frame angle steps and the rise step:
                    //   V[2] == -1   -> table A: -pi, -2.243995, -1.346397, -0.448799 and their mirrors
                    //   0 <= V[2] < 5 -> table B: -1.4, -1.0, -0.6, -0.2 and their mirrors
                    //   otherwise      -> pi * V[2] / 8192 (0x001B84C4: the 0x45000000 divisor)
                    // The distance (V[3]) and the height (V[4]) are hundredths, and -1 means a random
                    // value in the retail ranges 1.5..4.0, 8.0..12.0 and 4.0..8.0 (0x0018FE10).
                    float heading = RetailDriftHeading(v2);
                    float distance = v3 == -1 ? 1.5f + (float)_random.NextDouble() * 2.5f : v3 / 100f;
                    float height = v4 == -1 ? 8f + (float)_random.NextDouble() * 4f : v4 / 100f;
                    float step = v5 == -1 ? 4f + (float)_random.NextDouble() * 4f : v5 / 100f;
                    // The two angle steps the tick adds are random within plus or minus pi/16
                    // (0x001B85A0: 0x0018FE10 with -pi/16 .. +pi/16).
                    float angleStepX = (float)(_random.NextDouble() - 0.5) * (MathF.PI / 8f);
                    float angleStepZ = (float)(_random.NextDouble() - 0.5) * (MathF.PI / 8f);
                    RetailHookSlot slot = InstallRetailHook(hook, aid, persistent: true, limit: 0);
                    slot.Arg0 = v1;
                    slot.Arg1 = v2;
                    slot.Arg2 = v3;
                    slot.Arg3 = v4;
                    slot.Arg4 = v5;
                    slot.DriftHeading = heading;
                    slot.DriftDistance = distance;
                    slot.DriftHeight = height;
                    slot.DriftStep = step;
                    slot.DriftAngleX = angleStepX;
                    slot.DriftAngleZ = angleStepZ;
                    slot.DriftRise = height;
                    _timedHooks.RemoveAll(t => (t.Kind == TimedHookKind.BackgroundVisualEffect || t.Kind == TimedHookKind.RetailPersistentHook) && t.HookId == hook);
                    _timedHooks.Add(new TimedHookTask
                    {
                        Kind = TimedHookKind.RetailPersistentHook,
                        HookId = hook,
                        ActorId = aid,
                        RemainingFrames = int.MaxValue,
                        TotalFrames = int.MaxValue,
                    });
                }
                break;
            case 2080:
                context.Host.StartCameraTrack(new WildArmsCameraTrack([]));
                break;
            case 2082:
            {
                if (_currentImage is not null && context.Variables.Count > 1)
                {
                    uint addr = unchecked((uint)context.Variables[1]);
                    if (_currentImage.Holds(addr))
                        context.Host.StartCameraTrack(_currentImage.ReadCameraTrack(addr, autoAdvance: v2 != 0));
                }
                break;
            }
            case 2112:
                CutsceneBeat = 0;
                context.Host.SetCutsceneBeat(0);
                break;
            case 2065:
            {
                // SCUS_972.03 0x001ab300: bitwise register ALU — V[V[1]] = V[V[2]] (& | ^) V[V[3]] for V[4] == 1 (AND), 2 (OR), 3 (XOR).
                int dst = NormalizeVariableIndex(v1, context.Variables.Count);
                int lhs = NormalizeVariableIndex(v2, context.Variables.Count);
                int rhs = NormalizeVariableIndex(v3, context.Variables.Count);
                if (dst >= 0 && lhs >= 0 && rhs >= 0)
                {
                    if (v4 == 1) context.Variables[dst] = context.Variables[lhs] & context.Variables[rhs];
                    else if (v4 == 2) context.Variables[dst] = context.Variables[lhs] | context.Variables[rhs];
                    else if (v4 == 3) context.Variables[dst] = context.Variables[lhs] ^ context.Variables[rhs];
                }
                break;
            }
            case 2014:
            case 2017:
                // SCUS_972.03 0x001a5110 / 0x001a5500: synchronize cutscene camera eye/target spherical coordinates.
                context.Host.SetCameraPoint(false, (int)MathF.Round(CameraEye.X), (int)MathF.Round(CameraEye.Y), (int)MathF.Round(CameraEye.Z), 0);
                context.Host.SetCameraPoint(true, (int)MathF.Round(CameraTarget.X), (int)MathF.Round(CameraTarget.Y), (int)MathF.Round(CameraTarget.Z), 0);
                break;
            case 2025:
                // SCUS_972.03 0x001a6c30: store stage camera/effect offset parameters (V[1], V[2]).
                StageMotionParam = (short)v1;
                break;
            case 2035:
                // SCUS_972.03 0x001a7ce0: reload party Drifter CLUT palettes (9028..9040) -> restore neutral 4096 tints on slots 0..3.
                for (int d = 0; d < 4; d++)
                {
                    int slot = ResolveHookActorSlot(-100 - d);
                    if (slot >= 0 && slot < _actorTints.Length) _actorTints[slot] = (4096, 4096, 4096);
                    context.Host.SetActorTint(-100 - d, 4096, 4096, 4096);
                }
                break;
            case 2042:
            case 2044:
            {
                // SCUS_972.03 0x001a8860 / 0x001a8910: lock camera look-at target onto player position (2042) or player head joint (2044).
                var pp = _actorPositions[0];
                int yOff = hook == 2044 ? -70 : 0;
                CameraTarget = (pp.X, pp.Y + yOff, pp.Z);
                context.Host.SetCameraPoint(true, (int)MathF.Round(CameraTarget.X), (int)MathF.Round(CameraTarget.Y), (int)MathF.Round(CameraTarget.Z), 0);
                break;
            }
            case 2089:
                // SCUS_972.03 0x001b1110 -> 0x0012eb10: stop active field camera shake and reset player camera offset.
                SetCameraShake(0, 0f);
                break;
            case 2078:
            {
                // SCUS_972.03 0x001aefa0 / 0x001af130: linear camera FOV/focal-length tween (V[1]=FOV*100 deg, V[2]=frames).
                // Returns V[0]=0 if already active (0x1a3be0); V[2]<=0 applies immediately and returns V[0]=1.
                if (_timedHooks.Exists(t => t.HookId == 2078))
                {
                    if (context.Variables.Count > 0) context.Variables[0] = 0;
                    break;
                }
                float fovDeg = Math.Clamp(v1 / 100f, 1f, 179f);
                float tanHalf = MathF.Tan((fovDeg * MathF.PI) / 360f);
                float targetFocal = tanHalf > 1e-4f ? 320f / tanHalf : DefaultCameraFocalLength;
                if (v2 <= 0)
                {
                    CameraFovDegrees = fovDeg;
                    CameraFocalLength = targetFocal;
                    if (context.Variables.Count > 0) context.Variables[0] = 1;
                }
                else
                {
                    _timedHooks.Add(new TimedHookTask
                    {
                        Kind = TimedHookKind.CameraFocalZoom,
                        HookId = 2078,
                        RemainingFrames = v2,
                        TotalFrames = v2,
                        ElapsedFrames = 0,
                        Value0 = CameraFocalLength,
                        Target0 = targetFocal,
                        Value1 = CameraFovDegrees,
                        Target1 = fovDeg,
                    });
                }
                break;
            }
            case 2098:
            {
                // SCUS_972.03 0x001b19b0 / 0x001b1b50: linear camera Z-roll tween (V[3]=angle*2048/PI wrapped to [-PI,PI], V[6]=frames).
                // Returns V[0]=0 if already active (0x1a3be0); V[6]<=0 applies immediately and returns V[0]=1.
                if (_timedHooks.Exists(t => t.HookId == 2098))
                {
                    if (context.Variables.Count > 0) context.Variables[0] = 0;
                    break;
                }
                float targetRoll = (v3 * MathF.PI) / 2048f;
                while (targetRoll > MathF.PI) targetRoll -= 2f * MathF.PI;
                while (targetRoll < -MathF.PI) targetRoll += 2f * MathF.PI;
                if (v6 <= 0)
                {
                    CameraRotationRad = (CameraRotationRad.X, CameraRotationRad.Y, targetRoll);
                    if (context.Variables.Count > 0) context.Variables[0] = 1;
                }
                else
                {
                    _timedHooks.Add(new TimedHookTask
                    {
                        Kind = TimedHookKind.CameraRollFade,
                        HookId = 2098,
                        RemainingFrames = v6,
                        TotalFrames = v6,
                        ElapsedFrames = 0,
                        Value0 = CameraRotationRad.Z,
                        Target0 = targetRoll,
                    });
                }
                break;
            }
            case 2121:
            {
                // SCUS_972.03 0x001b72b0 / 0x001b7410 & 0x0018f770: actor multi-waypoint spline/path motion
                // (V[1]=moving actor, V[2..9]=waypoint actor IDs, V[12..19]=segment frames, -1 terminated; missing actor -> V[0]=-1).
                int actorSlot = ResolveHookActorSlot(v1);
                if (actorSlot < 0 || actorSlot >= _actorPositions.Length)
                {
                    if (context.Variables.Count > 0) context.Variables[0] = -1;
                    break;
                }
                var pts = new List<(float X, float Y, float Z, int SegmentFrames)>(8);
                bool badWaypoint = false;
                for (int wi = 0; wi < 8; wi++)
                {
                    if (wi > 0 && (1 + wi >= context.Variables.Count || context.Variables[1 + wi] == 0)) break;
                    if (2 + wi >= context.Variables.Count) break;
                    int wpActorId = context.Variables[2 + wi];
                    int wpSlot = ResolveHookActorSlot(wpActorId);
                    if (wpSlot < 0 || wpSlot >= _actorPositions.Length) { badWaypoint = true; break; }
                    int segFrames = (12 + wi) < context.Variables.Count ? context.Variables[12 + wi] : -1;
                    var wpPos = _actorPositions[wpSlot];
                    pts.Add((wpPos.X, wpPos.Y, wpPos.Z, segFrames));
                    if (segFrames == -1) break;
                }
                if (badWaypoint)
                {
                    if (context.Variables.Count > 0) context.Variables[0] = -1;
                    break;
                }
                int totalPathFrames = 0;
                foreach (var pt in pts)
                {
                    if (pt.SegmentFrames == -1) break;
                    if (pt.SegmentFrames > 0) totalPathFrames += pt.SegmentFrames;
                }
                if (pts.Count > 0 && totalPathFrames <= 0)
                {
                    var last = pts[^1];
                    _actorPositions[actorSlot] = (last.X, last.Y, last.Z);
                    context.Host.MoveActor(v1, new WildArmsMove((int)MathF.Round(last.X), (int)MathF.Round(last.Z), (int)MathF.Round(last.Y), 0, false));
                }
                else if (pts.Count > 0)
                {
                    _timedHooks.RemoveAll(t => t.Kind == TimedHookKind.ActorWaypointPath && t.ActorId == v1);
                    _timedHooks.Add(new TimedHookTask
                    {
                        Kind = TimedHookKind.ActorWaypointPath,
                        HookId = 2121,
                        ActorId = v1,
                        RemainingFrames = totalPathFrames,
                        TotalFrames = totalPathFrames,
                        ElapsedFrames = 0,
                        Waypoints = pts.ToArray(),
                    });
                }
                break;
            }
            case 2168:
            {
                // SCUS_972.03 0x001c36a0 / 0x001c3780: linear scene ambient/fog RGB fade (V[2..4]=RGB or -1 keep current, V[6]=frames).
                // Returns V[0]=0 if already active (0x1a3be0); writes 0x6690D0..0x6690DC (same RGB/enable struct as 2073).
                if (_timedHooks.Exists(t => t.HookId == 2168))
                {
                    if (context.Variables.Count > 0) context.Variables[0] = 0;
                    break;
                }
                var cur = SceneAmbientColor;
                int nr = v2 == -1 ? cur.R : Math.Clamp(v2, 0, 255);
                int ng = v3 == -1 ? cur.G : Math.Clamp(v3, 0, 255);
                int nb = v4 == -1 ? cur.B : Math.Clamp(v4, 0, 255);
                if (v6 <= 0)
                {
                    SceneAmbientColor = (1, nr, ng, nb, cur.Param);
                    var fog = new WildArmsStageFog(cur.Param > 0, nr, ng, nb, cur.Param);
                    LastStageFog = fog;
                    context.Host.SetStageFog(fog);
                }
                else
                {
                    _timedHooks.RemoveAll(t => t.Kind == TimedHookKind.SceneAmbientFade);
                    _timedHooks.Add(new TimedHookTask
                    {
                        Kind = TimedHookKind.SceneAmbientFade,
                        HookId = 2168,
                        Phase = 1,
                        RemainingFrames = v6,
                        TotalFrames = v6,
                        ElapsedFrames = 0,
                        Value0 = cur.R,
                        Value1 = cur.G,
                        Value2 = cur.B,
                        Value3 = cur.Param,
                        Target0 = nr,
                        Target1 = ng,
                        Target2 = nb,
                        Target3 = cur.Param,
                    });
                }
                break;
            }
            case 2051:
            case 2052:
            case 2167:
            {
                // SCUS_972.03 timed cutscene particle/prop visual hooks (0x1a96c0, 0x1a9bf0, 0x1c3400).
                if (hook == 2167 && v2 > 0)
                    context.Host.ScaleActor(v1, v2, v2, v2);
                int frames = Math.Max(1, v2 > 0 && v2 <= 600 ? v2 : 16);
                _timedHooks.Add(new TimedHookTask
                {
                    Kind = TimedHookKind.BackgroundVisualEffect,
                    HookId = hook,
                    ActorId = v1,
                    RemainingFrames = frames,
                    TotalFrames = frames,
                    Value0 = v1,
                    Target0 = v2,
                });
                break;
            }
            case 2172:
                // SCUS_972.03 0x001c3990 -> 0x001c3920: stop active stage loop SFX 0x00904018 and restore stage prop visibility.
                context.Host.PlaySound(new WildArmsSound(0, 0x00904018, 0, 0));
                break;
            case 2107:
            case 2177:
                // SCUS_972.03 0x001b53e0 / 0x001a3d50: explicit retail no-op / empty global hook table entries.
                break;
            case 56:
                if (context.Variables.Count > 3)
                    context.Host.AttachActor(context.Variables[1], context.Variables[2], context.Variables[3]);
                break;
            case 1:
            case 2:
                if (context.Variables.Count > 4)
                    context.Host.SetScrollingProp(context.Variables[1], context.Variables[3], context.Variables[4], context.Variables[2]);
                break;
        }
    }

    /// <summary>
    /// Advances all active multi-frame retail global hooks (<c>2019, 2039, 2049, 2062, 2073, 2113, 2115, 2120,
    /// 2122, 2126, 2127, 2134, 2152, 2154</c>), camera shake, and scene tint timers by one 60Hz PS2 frame,
    /// emitting typed <see cref="IWildArmsHost"/> updates. Returns the remaining active timed hook count.
    /// </summary>
    public int TickActiveHooks(IWildArmsHost host)
    {
        if (CameraShakeFrames > 0) CameraShakeFrames--;
        if (_sceneTintFramesRemaining > 0) _sceneTintFramesRemaining--;
        for (int i = _timedHooks.Count - 1; i >= 0; i--)
        {
            TimedHookTask t = _timedHooks[i];
            bool done = false;
            switch (t.Kind)
            {
                case TimedHookKind.ChestOpen:
                {
                    var e = _actorEulerRad[t.ActorId];
                    float nx = e.X + t.Delta0;
                    ApplyActorAxisEuler(t.ActorId, 0, nx, host);
                    if (--t.RemainingFrames <= 0) done = true;
                    break;
                }
                case TimedHookKind.ActorAxisRotate:
                {
                    var e = _actorEulerRad[t.ActorId];
                    float cur = t.Axis == 0 ? e.X : (t.Axis == 1 ? e.Y : e.Z);
                    t.RemainingFrames--;
                    float next = t.RemainingFrames <= 0 ? t.Target0 : WrapAnglePi(cur + t.Delta0);
                    ApplyActorAxisEuler(t.ActorId, t.Axis, next, host);
                    if (t.RemainingFrames <= 0) done = true;
                    break;
                }
                case TimedHookKind.ScreenFadeOverlay:
                {
                    // SCUS_972.03 0x001A9454..0x001A94A8: the retail fade moves the counter at
                    // slot+0x02 by two a frame.  Fading in (slot+0x00 == 0) it climbs from 0 and is
                    // held at 128 once it reaches it -- 64 frames -- and the hook stays registered.
                    // Fading out (slot+0x00 == 1) it falls from 128, and the frame it first reads
                    // below zero the hook frees its slot (0x001A94A4) -- 65 frames.
                    if (t.Phase == 0)
                    {
                        t.Value0 = MathF.Min(128f, t.Value0 + 2f);
                        var ov = new WildArmsScreenOverlay((short)t.Value0, 0, 0, 640, 448);
                        ActiveScreenOverlay = ov;
                        host.SetScreenOverlay(ov);
                        // Phase 0 stays active until a second hook 2049 call flips Phase = 1 to fade out.
                    }
                    else
                    {
                        t.Value0 -= 2f;
                        var ov = new WildArmsScreenOverlay((short)MathF.Max(0f, t.Value0), 0, 0, 640, 448);
                        ActiveScreenOverlay = ov;
                        host.SetScreenOverlay(ov);
                        if (t.Value0 < 0f) done = true;
                    }
                    break;
                }
                case TimedHookKind.ActorAlphaFade:
                {
                    t.RemainingFrames--;
                    t.Value0 = t.RemainingFrames <= 0 ? t.Target0 : Math.Clamp(t.Value0 + t.Delta0, 0f, 255f);
                    int alpha = Math.Clamp((int)MathF.Round(t.Value0), 0, 255);
                    int aid = ResolveHookActorSlot(t.ActorId);
                    if (aid >= 0 && aid < _actorAlphas.Length) _actorAlphas[aid] = alpha;
                    host.SetActorAlpha(t.ActorId, alpha);
                    if (t.RemainingFrames <= 0) done = true;
                    break;
                }
                case TimedHookKind.SceneAmbientFade:
                {
                    t.ElapsedFrames++;
                    t.RemainingFrames--;
                    float frac = t.TotalFrames > 0 ? Math.Clamp(t.ElapsedFrames / (float)t.TotalFrames, 0f, 1f) : 1f;
                    int r = Math.Clamp((int)MathF.Round(t.Value0 + (t.Target0 - t.Value0) * frac), 0, 255);
                    int g = Math.Clamp((int)MathF.Round(t.Value1 + (t.Target1 - t.Value1) * frac), 0, 255);
                    int b = Math.Clamp((int)MathF.Round(t.Value2 + (t.Target2 - t.Value2) * frac), 0, 255);
                    int p = Math.Max(0, (int)MathF.Round(t.Value3 + (t.Target3 - t.Value3) * frac));
                    SceneAmbientColor = (t.Phase, r, g, b, p);
                    var fog = new WildArmsStageFog(t.Phase != 0 && p > 0, r, g, b, p);
                    LastStageFog = fog;
                    host.SetStageFog(fog);
                    if (t.RemainingFrames <= 0) done = true;
                    break;
                }
                case TimedHookKind.ScreenVignette:
                {
                    t.ElapsedFrames++;
                    int alpha;
                    if (t.Phase == 1)
                    {
                        alpha = (int)MathF.Round(128f * Math.Clamp(t.ElapsedFrames / (float)Math.Max(1, t.TotalFrames), 0f, 1f));
                        if (t.ElapsedFrames >= t.TotalFrames) { t.ElapsedFrames = 0; t.Phase = t.HoldFrames > 0 ? 2 : 3; }
                    }
                    else if (t.Phase == 2)
                    {
                        alpha = 128;
                        if (t.ElapsedFrames >= t.HoldFrames) { t.ElapsedFrames = 0; t.Phase = 3; }
                    }
                    else
                    {
                        alpha = (int)MathF.Round(128f * Math.Clamp(1f - t.ElapsedFrames / (float)Math.Max(1, t.FadeOutFrames), 0f, 1f));
                        if (t.ElapsedFrames >= t.FadeOutFrames) { alpha = 0; done = true; }
                    }
                    var ov = new WildArmsScreenOverlay((short)alpha, 0, 0, 640, 448);
                    ActiveScreenOverlay = ov;
                    host.SetScreenOverlay(ov);
                    break;
                }
                case TimedHookKind.ObjectShatter:
                    if (--t.RemainingFrames <= 0) done = true;
                    break;
                case TimedHookKind.RepeatingSfx:
                {
                    t.DelayFrames--;
                    if (t.DelayFrames < 0)
                    {
                        host.PlaySound(new WildArmsSound(t.Bank, t.SoundId, 127, 0));
                        t.RepeatCount--;
                        if (t.RepeatCount <= 0) done = true;
                        else t.DelayFrames = t.IntervalFrames;
                    }
                    break;
                }
                case TimedHookKind.CameraFocalZoom:
                {
                    t.ElapsedFrames++;
                    t.RemainingFrames--;
                    if (t.RemainingFrames <= 0)
                    {
                        CameraFocalLength = t.Target0;
                        if (t.HookId == 2078) CameraFovDegrees = t.Target1;
                        done = true;
                    }
                    else if (t.HookId == 2078)
                    {
                        float u = t.TotalFrames > 0 ? Math.Clamp(t.ElapsedFrames / (float)t.TotalFrames, 0f, 1f) : 1f;
                        CameraFocalLength = t.Value0 + (t.Target0 - t.Value0) * u;
                        CameraFovDegrees = t.Value1 + (t.Target1 - t.Value1) * u;
                    }
                    else
                    {
                        float s = MathF.Sin((MathF.PI * 0.5f) * t.RemainingFrames / Math.Max(1, t.TotalFrames));
                        CameraFocalLength = t.Target0 + (t.Value0 - t.Target0) * s;
                    }
                    break;
                }
                case TimedHookKind.CameraRollFade:
                {
                    t.ElapsedFrames++;
                    t.RemainingFrames--;
                    float u = t.TotalFrames > 0 ? Math.Clamp(t.ElapsedFrames / (float)t.TotalFrames, 0f, 1f) : 1f;
                    float roll = t.RemainingFrames <= 0 ? t.Target0 : t.Value0 + (t.Target0 - t.Value0) * u;
                    CameraRotationRad = (CameraRotationRad.X, CameraRotationRad.Y, roll);
                    if (t.RemainingFrames <= 0) done = true;
                    break;
                }
                case TimedHookKind.ActorWaypointPath:
                {
                    t.ElapsedFrames++;
                    t.RemainingFrames--;
                    int slot = ResolveHookActorSlot(t.ActorId);
                    var wps = t.Waypoints;
                    if (slot >= 0 && slot < _actorPositions.Length && wps is { Length: > 0 })
                    {
                        float px = wps[^1].X, py = wps[^1].Y, pz = wps[^1].Z;
                        if (t.RemainingFrames > 0 && wps.Length >= 2)
                        {
                            int acc = 0;
                            for (int wi = 0; wi < wps.Length - 1; wi++)
                            {
                                int seg = wps[wi].SegmentFrames;
                                if (seg <= 0) continue;
                                if (t.ElapsedFrames <= acc + seg)
                                {
                                    float u = Math.Clamp((t.ElapsedFrames - acc) / (float)seg, 0f, 1f);
                                    px = wps[wi].X + (wps[wi + 1].X - wps[wi].X) * u;
                                    py = wps[wi].Y + (wps[wi + 1].Y - wps[wi].Y) * u;
                                    pz = wps[wi].Z + (wps[wi + 1].Z - wps[wi].Z) * u;
                                    break;
                                }
                                acc += seg;
                            }
                        }
                        _actorPositions[slot] = (px, py, pz);
                        host.MoveActor(t.ActorId, new WildArmsMove((int)MathF.Round(px), (int)MathF.Round(pz), (int)MathF.Round(py), 0, false));
                    }
                    if (t.RemainingFrames <= 0) done = true;
                    break;
                }
                case TimedHookKind.CameraTargetGlide:
                {
                    t.RemainingFrames--;
                    if (t.RemainingFrames <= 0)
                    {
                        CameraTarget = (t.Target0, t.Target1, t.Target2);
                        done = true;
                    }
                    else
                    {
                        float s = MathF.Sin((MathF.PI * 0.5f) * t.RemainingFrames / Math.Max(1, t.TotalFrames));
                        CameraTarget = (
                            t.Target0 + (t.Value0 - t.Target0) * s,
                            t.Target1 + (t.Value1 - t.Target1) * s,
                            t.Target2 + (t.Value2 - t.Target2) * s);
                    }
                    host.SetCameraPoint(true, (int)MathF.Round(CameraTarget.X), (int)MathF.Round(CameraTarget.Y), (int)MathF.Round(CameraTarget.Z), 0);
                    break;
                }
                case TimedHookKind.CameraTargetEasePlayer:
                {
                    t.Value0 -= t.Value0 / 12f;
                    t.Value1 -= t.Value1 / 12f;
                    t.Value2 -= t.Value2 / 12f;
                    t.RemainingFrames--;
                    var p = _actorPositions[0];
                    if (t.RemainingFrames <= 0 || (MathF.Abs(t.Value0) < 0.5f && MathF.Abs(t.Value1) < 0.5f && MathF.Abs(t.Value2) < 0.5f))
                    {
                        CameraTarget = (p.X, p.Y - 80f, p.Z);
                        done = true;
                    }
                    else
                    {
                        CameraTarget = (p.X + t.Value0, (p.Y - 80f) + t.Value1, p.Z + t.Value2);
                    }
                    host.SetCameraPoint(true, (int)MathF.Round(CameraTarget.X), (int)MathF.Round(CameraTarget.Y), (int)MathF.Round(CameraTarget.Z), 0);
                    break;
                }
                case TimedHookKind.ActorTintFade:
                {
                    t.RemainingFrames--;
                    int aid = ResolveHookActorSlot(t.ActorId);
                    if (t.RemainingFrames <= 0)
                    {
                        int r = (int)MathF.Round(t.Target0);
                        int g = (int)MathF.Round(t.Target1);
                        int b = (int)MathF.Round(t.Target2);
                        if (aid >= 0 && aid < _actorTints.Length) _actorTints[aid] = (r, g, b);
                        host.SetActorTint(t.ActorId, r, g, b);
                        done = true;
                    }
                    else
                    {
                        t.Value0 += t.Delta0;
                        t.Value1 += t.Delta1;
                        t.Value2 += t.Delta2;
                        int r = (int)MathF.Round(t.Value0);
                        int g = (int)MathF.Round(t.Value1);
                        int b = (int)MathF.Round(t.Value2);
                        if (aid >= 0 && aid < _actorTints.Length) _actorTints[aid] = (r, g, b);
                        host.SetActorTint(t.ActorId, r, g, b);
                    }
                    break;
                }
                case TimedHookKind.ActorBounceDrop:
                {
                    float dy = (t.TotalFrames - t.ElapsedFrames) * 0.07f;
                    t.ElapsedFrames++;
                    t.RemainingFrames--;
                    var p = _actorPositions[t.ActorId];
                    float ny = p.Y - dy;
                    _actorPositions[t.ActorId] = (p.X, ny, p.Z);
                    host.MoveActor(t.ActorId, new WildArmsMove((int)MathF.Round(p.X), (int)MathF.Round(p.Z), (int)MathF.Round(ny), 0, false));
                    if (t.RemainingFrames <= 0)
                    {
                        host.SetGameValue(0x575, 0);
                        done = true;
                    }
                    break;
                }
                case TimedHookKind.ActorFadeDespawn:
                {
                    t.Value0 = MathF.Max(0f, t.Value0 - 4f);
                    int alpha = (int)MathF.Round(t.Value0);
                    int aid = ResolveHookActorSlot(t.ActorId);
                    if (aid >= 0 && aid < _actorAlphas.Length) _actorAlphas[aid] = alpha;
                    host.SetActorAlpha(t.ActorId, alpha);
                    if (alpha <= 0)
                    {
                        if (aid >= 0 && aid < _actorVisible.Length)
                        {
                            _actorVisible[aid] = false;
                            _actorFlagWords[aid, 1] = unchecked((short)(unchecked((ushort)_actorFlagWords[aid, 1]) & ~0x40));
                        }
                        host.SetActorVisible(t.ActorId, false);
                        host.SetGameValue(0x575, 0);
                        done = true;
                    }
                    break;
                }
                case TimedHookKind.ActorScaleFade:
                {
                    t.RemainingFrames--;
                    int sx, sy, sz;
                    if (t.RemainingFrames <= 0)
                    {
                        sx = (int)MathF.Round(t.Target0);
                        sy = (int)MathF.Round(t.Target1);
                        sz = (int)MathF.Round(t.Target2);
                        done = true;
                    }
                    else
                    {
                        t.Value0 += t.Delta0;
                        t.Value1 += t.Delta1;
                        t.Value2 += t.Delta2;
                        sx = (int)MathF.Round(t.Value0);
                        sy = (int)MathF.Round(t.Value1);
                        sz = (int)MathF.Round(t.Value2);
                    }
                    _actorScales[t.ActorId] = (sx, sy, sz);
                    host.ScaleActor(t.ActorId, sx, sy, sz);
                    break;
                }
                case TimedHookKind.PlayerJumpArc:
                {
                    t.ElapsedFrames++;
                    t.RemainingFrames--;
                    float u = t.TotalFrames > 0 ? Math.Clamp(t.ElapsedFrames / (float)t.TotalFrames, 0f, 1f) : 1f;
                    float x = t.Value0 + (t.Target0 - t.Value0) * u;
                    float z = t.Value2 + (t.Target2 - t.Value2) * u;
                    float baseY = t.Value1 + (t.Target1 - t.Value1) * u;
                    float arc = 4f * u * (1f - u) * t.Delta0;
                    float y = baseY - arc; // PS2 Y-down: upward jump reduces Y
                    _actorPositions[0] = (x, y, z);
                    host.MoveActor(0, new WildArmsMove((int)MathF.Round(x), (int)MathF.Round(z), (int)MathF.Round(y), 0, false));
                    if (t.RemainingFrames <= 0) done = true;
                    break;
                }
                case TimedHookKind.ActorTremor:
                {
                    t.RemainingFrames--;
                    if (t.RemainingFrames <= 0)
                    {
                        _actorPositions[t.ActorId] = (t.Value0, t.Value1, t.Value2);
                        host.MoveActor(t.ActorId, new WildArmsMove((int)MathF.Round(t.Value0), (int)MathF.Round(t.Value2), (int)MathF.Round(t.Value1), 0, false));
                        done = true;
                    }
                    else
                    {
                        float ox = ((t.RemainingFrames & 1) == 0 ? 1f : -1f) * t.Delta0;
                        _actorPositions[t.ActorId] = (t.Value0 + ox, t.Value1, t.Value2);
                        host.MoveActor(t.ActorId, new WildArmsMove((int)MathF.Round(t.Value0 + ox), (int)MathF.Round(t.Value2), (int)MathF.Round(t.Value1), 0, false));
                    }
                    break;
                }
                case TimedHookKind.DelayedEventTrigger:
                {
                    // SCUS_972.03 0x001B7E9C: the retail tick looks at the gate register first.
                    // V[3] names a script register. While that register does not read exactly 1 the
                    // delay stands still; when it does read 1 the hook clears the register and the
                    // gate for good. Only a tick with no gate left decrements the delay. When the
                    // delay has gone negative the event is launched through 0x001774A0 and the slot
                    // is freed.
                    int gate = t.Phase;
                    if (gate != 0)
                    {
                        // The gate names a register; the retail tick reads it and, only when it reads
                        // exactly 1, clears the register and the gate. The delay does not move while
                        // a gate is still in place.
                        if (_world is { } gateWorld)
                        {
                            int gi = NormalizeVariableIndex(gate, gateWorld.ScriptRegisters.Count);
                            if (gi >= 0 && gateWorld.ScriptRegisters[gi] == 1)
                            {
                                gateWorld.ScriptRegisters[gi] = 0;
                                t.Phase = 0;
                            }
                        }
                    }
                    else
                    {
                        t.DelayFrames--;
                    }
                    if (t.DelayFrames < 0)
                    {
                        PendingDelayedEventId = t.ActorId;
                        done = true;
                    }
                    break;
                }
                case TimedHookKind.ActorOneShotAnim:
                {
                    if (--t.RemainingFrames <= 0)
                    {
                        int aid = ResolveHookActorSlot(t.ActorId);
                        if (aid >= 0 && aid < _actorAnims.Length) _actorAnims[aid] = t.Phase;
                        host.SetGameValue(0x575, 0);
                        host.PlayActorAnimation(new WildArmsActorAnimation((short)t.ActorId, (short)t.Phase, 5));
                        done = true;
                    }
                    break;
                }
                case TimedHookKind.LightVectorFade:
                {
                    t.ElapsedFrames++;
                    t.RemainingFrames--;
                    float u = t.TotalFrames > 0 ? Math.Clamp(t.ElapsedFrames / (float)t.TotalFrames, 0f, 1f) : 1f;
                    LightDirection = (
                        t.Value0 + (t.Target0 - t.Value0) * u,
                        t.Value1 + (t.Target1 - t.Value1) * u,
                        t.Value2 + (t.Target2 - t.Value2) * u);
                    if (t.RemainingFrames <= 0) done = true;
                    break;
                }
                case TimedHookKind.LightColorFade:
                {
                    t.ElapsedFrames++;
                    t.RemainingFrames--;
                    float u = t.TotalFrames > 0 ? Math.Clamp(t.ElapsedFrames / (float)t.TotalFrames, 0f, 1f) : 1f;
                    int r = (int)MathF.Round(t.Value0 + (t.Target0 - t.Value0) * u);
                    int g = (int)MathF.Round(t.Value1 + (t.Target1 - t.Value1) * u);
                    int b = (int)MathF.Round(t.Value2 + (t.Target2 - t.Value2) * u);
                    LightColor = (r, g, b);
                    if (t.RemainingFrames <= 0) done = true;
                    break;
                }
                case TimedHookKind.ActorLinearMove:
                {
                    t.ElapsedFrames++;
                    t.RemainingFrames--;
                    float u = t.TotalFrames > 0 ? Math.Clamp(t.ElapsedFrames / (float)t.TotalFrames, 0f, 1f) : 1f;
                    float x = t.Value0 + (t.Target0 - t.Value0) * u;
                    float y = t.Value1 + (t.Target1 - t.Value1) * u;
                    float z = t.Value2 + (t.Target2 - t.Value2) * u;
                    _actorPositions[t.ActorId] = (x, y, z);
                    host.MoveActor(t.ActorId, new WildArmsMove((int)MathF.Round(x), (int)MathF.Round(z), (int)MathF.Round(y), 0, false));
                    if (t.RemainingFrames <= 0) done = true;
                    break;
                }
                case TimedHookKind.ActorBlink:
                {
                    t.RemainingFrames--;
                    int alpha = t.RemainingFrames <= 0 ? (int)MathF.Round(t.Value0) : ((t.RemainingFrames & 2) == 0 ? 64 : 255);
                    int aid = ResolveHookActorSlot(t.ActorId);
                    if (aid >= 0 && aid < _actorAlphas.Length) _actorAlphas[aid] = alpha;
                    host.SetActorAlpha(t.ActorId, alpha);
                    if (t.RemainingFrames <= 0) done = true;
                    break;
                }
                case TimedHookKind.BackgroundVisualEffect:
                    if (--t.RemainingFrames <= 0)
                    {
                        if (t.HookId is 2153 or 2156)
                            host.SetGameValue(0x575, 0);
                        done = true;
                    }
                    break;
                case TimedHookKind.RetailPersistentHook:
                {
                    // SCUS_972.03 0x001848B0: the frame scheduler walks the 64 hook-state pool slots
                    // and calls each live hook's own tick. The hook leaves the pool only when its
                    // tick clears the slot's hook id (sh zero,128(slot)); 2034, 2071, 2097 and 2150
                    // never do, so they stay live until a later hook call replaces them.
                    RetailHookSlot? slot = _retailHookSlots.Find(s => s.HookId == t.HookId);
                    if (slot is null)
                    {
                        done = true;
                        break;
                    }
                    // The retail tick compares its counter with the limit *before* incrementing it
                    // (SCUS_972.03 0x001A81A4: lh v0,0(s0); slti v0,v0,48 -> sh zero,128(s0)), so with
                    // a limit of N the hook deregisters on the tick where its counter has already
                    // reached N, i.e. on tick N+1 counting from the first tick after the init.
                    if (!slot.Persistent && slot.Limit > 0 && slot.Counter >= slot.Limit)
                    {
                        ReleaseRetailHook(slot);
                        done = true;
                        break;
                    }
                    slot.Counter++;
                    // SCUS_972.03 0x001AD1A4 (hook 2074) and 0x001AD948 (hook 2075): the tick walks the
                    // stage's actors, finds the one the player has walked into, reads its object id and
                    // awards the gem through 0x0018E420 (VIT for 202/205) and 0x0018E4B0 (encounter
                    // gauge for 200/203), then clears the slot when the actor it watches is gone.
                    if (t.HookId is 2074 or 2075) CollectScriptedFieldGem(t.HookId, host);
                    if (t.HookId == 2133) DriftActor(slot, host);
                    if (slot.Countdown != 0 || !slot.CountdownStopAtZero)
                    {
                        // SCUS_972.03 0x001b5874 (hook 2111): the tick subtracts its step from the
                        // countdown and releases the slot once the countdown reaches zero or below.
                        // SCUS_972.03 0x001ac574 (hook 2071): the same shape, but the countdown is
                        // decremented by one and the slot is released only once it falls *below* zero,
                        // so the hook runs for V[2] + 1 frames.
                        slot.Countdown -= slot.CountdownStep;
                        bool finished = slot.CountdownStopAtZero ? slot.Countdown <= 0 : slot.Countdown < 0;
                        if (finished)
                        {
                            ReleaseRetailHook(slot);
                            done = true;
                            break;
                        }
                    }
                    break;
                }
            }
            if (done) _timedHooks.RemoveAt(i);
        }
        return _timedHooks.Count;
    }

    /// <summary>
    /// Moves the actor of hook <c>2133</c> one frame, the way the retail tick does
    /// (<c>SCUS_972.03 0x001B8870</c>):
    /// the actor's height rises by half the slot's rise step, the actor's X and Z angles advance by
    /// the slot's own angle steps with each wrapped at plus or minus pi, and the slot's two angle
    /// steps are damped by 0.6 while its heading advances by the drift distance.
    /// </summary>
    private void DriftActor(RetailHookSlot slot, IWildArmsHost host)
    {
        int aid = slot.ActorId;
        if (aid < 0 || aid >= _actorPositions.Length) return;
        var (x, y, z) = _actorPositions[aid];
        float y2 = y + slot.DriftRise * 0.5f;
        float yawX = WrapAnglePi(_actorEulerRad[aid].X + slot.DriftAngleX);
        float yawZ = WrapAnglePi(_actorEulerRad[aid].Z + slot.DriftAngleZ);
        _actorPositions[aid] = (x, y2, z);
        _actorEulerRad[aid] = (yawX, _actorEulerRad[aid].Y, yawZ);
        // The retail tick damps the slot's two angle steps by 0.6 and advances its heading by the
        // drift distance (0x001B8B00 / 0x001B8B3C).
        slot.DriftAngleX *= 0.6f;
        slot.DriftAngleZ *= 0.6f;
        slot.DriftHeading = WrapAnglePi(slot.DriftHeading + slot.DriftDistance);
        ApplyActorAxisEuler(aid, 0, yawX, host);
        ApplyActorAxisEuler(aid, 2, yawZ, host);
        host.MoveActor(aid, new WildArmsMove((int)MathF.Round(x), (int)MathF.Round(z), (int)MathF.Round(y2), 0, false));
    }

    /// <summary>
    /// Collects the dungeon Field Gem the player has walked into, for the scripted gem hooks
    /// <c>2074</c> and <c>2075</c>. The retail tick (<c>SCUS_972.03 0x001AD1A4</c> / <c>0x001AD948</c>)
    /// walks the stage's actors, finds the one the player is standing on, reads its object id and
    /// awards it through the very same routines the automatic pickup uses: <c>0x0018E420</c> gives
    /// VIT for object <c>202</c>/<c>205</c> and <c>0x0018E4B0</c> recharges the encounter gauge for
    /// object <c>200</c>/<c>203</c>. The stage scene does the work, since it knows the actors and
    /// their places, and reports the applied VIT/ECN delta.
    /// </summary>
    private void CollectScriptedFieldGem(int hookId, IWildArmsHost host) => host.CollectScriptedFieldGem(-1);

    private static float WrapAnglePi(float rad)
    {
        while (rad <= -MathF.PI) rad += MathF.Tau;
        while (rad > MathF.PI) rad -= MathF.Tau;
        return rad;
    }

    private void ApplyActorAxisEuler(int actorId, int axis, float angleRad, IWildArmsHost host)
    {
        var e = _actorEulerRad[actorId];
        var next = axis == 0 ? (angleRad, e.Y, e.Z)
            : axis == 1 ? (e.X, angleRad, e.Z)
            : (e.X, e.Y, angleRad);
        _actorEulerRad[actorId] = next;
        const float RadToPs2 = 2048f / MathF.PI;
        if (axis == 1)
        {
            int ps2 = (int)MathF.Round(angleRad * RadToPs2);
            _actorFacings[actorId] = ps2;
            host.FaceActor(actorId, ps2);
        }
        else
        {
            int rx = (int)MathF.Round(next.Item1 * RadToPs2);
            int ry = (int)MathF.Round(next.Item2 * RadToPs2);
            int rz = (int)MathF.Round(next.Item3 * RadToPs2);
            host.PlaceActor(new WildArmsActorPlacement(actorId, -1, -1, -1, rx, ry, rz, 0));
        }
    }

    private void OpFade(ScriptContext context)
    {
        sbyte mode = context.Reader.ReadSByte();
        if (mode == -1)
        {
            byte fromR = context.Reader.ReadByte();
            byte fromG = context.Reader.ReadByte();
            byte fromB = context.Reader.ReadByte();
            byte toR = context.Reader.ReadByte();
            byte toG = context.Reader.ReadByte();
            byte toB = context.Reader.ReadByte();
            byte blendMode = context.Reader.ReadByte();
            byte frames = context.Reader.ReadByte();
            ActiveFade = new Wild3EventFade(mode, fromR, fromG, fromB, toR, frames);
            context.Host.SetFade(new WildArmsFade(fromR, fromG, fromB, toR, toG, toB, blendMode, frames));
        }
        else if (mode is 0 or 1)
        {
            // SCUS_972.03 0x001746B0..0x001746D4: only modes 0 (fade in) and 1 (fade out) start a standard fade.
            byte target = mode == 0 ? (byte)0 : (byte)255;
            byte start = (byte)(255 - target);
            ActiveFade = new Wild3EventFade(mode, 0, 0, 0, target, 16);
            context.Host.SetFade(new WildArmsFade(start, start, start, target, target, target, 2, 16));
        }
    }

    /// <summary>
    /// The drift heading retail's hook <c>2133</c> draws for <c>V[2]</c>
    /// (<c>SCUS_972.03 0x001B7FB4</c> / <c>0x001B81F4</c> / <c>0x001B8428</c>).
    /// <para>
    /// <c>V[2] == -1</c> picks one of the eight headings <c>-pi, -2.243995, -1.346397, -0.448799</c> and
    /// their mirrors; <c>0 &lt;= V[2] &lt; 5</c> picks one of the seven headings
    /// <c>-1.4, -1.0, -0.6, -0.2</c> and their mirrors; any other value is
    /// <c>pi + (V[2] - 2) / pi</c>, wrapped into plus or minus pi. The heading is then jittered
    /// inside its own 0.35-wide band, the way the retail init offsets it by a random fraction of
    /// the gap.
    /// </para>
    /// </summary>
    private float RetailDriftHeading(int v2)
    {
        float[] tableA = [-MathF.PI, -2.243995f, -1.346397f, -0.448799f, 0.448799f, 1.346397f, 2.243995f, MathF.PI];
        float[] tableB = [-1.4f, -1.0f, -0.6f, -0.2f, 0.2f, 0.6f, 1.0f];
        float heading;
        if (v2 == -1)
        {
            heading = tableA[_random.Next(tableA.Length)];
        }
        else if (v2 >= 0 && v2 < 5)
        {
            heading = tableB[_random.Next(tableB.Length)];
        }
        else
        {
            // The retail build is pi * V[2] / 8192 (0x001B84C4: the 0x45000000 divisor), wrapped at
            // plus or minus pi by 0x001B844C.
            heading = WrapAnglePi(MathF.PI * v2 / 8192f);
        }
        // The heading is jittered inside its own 0.35-wide band (0x3F65C8FA).
        return heading + (((float)_random.NextDouble() - 0.5f) * 0.35f);
    }

    /// <summary>
    /// Resolves retail Event VM actor ID indirection (<c>SCUS_972.03 0x00174D54..0x00174D8C</c>, <c>0x00175F38..0x00175F74</c>,
    /// <c>0x0017618C..0x001761C8</c>, <c>0x00176EB4..0x00176F40</c>): <c>-1</c> maps to <see cref="CurrentEventActorId"/>
    /// (<c>0x00172E70</c>), and values <c>&lt;= -200</c> read <c>V[319 + rawActorId]</c>.
    /// </summary>
    private short ResolveRetailOpcodeActorId(ScriptContext context, short rawActorId)
    {
        short actor = rawActorId;
        if (actor == -1 && CurrentEventActorId >= 0)
            actor = CurrentEventActorId;
        if (actor <= -200)
        {
            int regIdx = 319 + actor;
            if (regIdx >= 0 && regIdx < context.Variables.Count)
                actor = (short)context.Variables[regIdx];
        }
        return actor;
    }

    /// <summary>
    /// Resolves retail Event VM active-leader sentinel <c>-104</c> (<c>SCUS_972.03 0x00174548</c>, <c>0x001759B0</c>,
    /// <c>0x001761D8</c>): maps <c>-104</c> to <c>101 + ActiveLeaderDrifterId</c> (101=Virginia..104=Gallows).
    /// </summary>
    private short ResolveRetailActiveLeaderActorId(short actorId) =>
        actorId == -104 ? (short)(101 + (_world?.ActiveLeaderDrifterId ?? 0)) : actorId;

    /// <summary>
    /// Resolves retail <c>OpActorPath</c> command <c>-15</c> coordinate indirection
    /// (<c>SCUS_972.03 0x0013DB30..0x0013DBD4</c>, <c>0x00176480..0x001764E4</c>):
    /// values in <c>-209..-200</c> read <c>V[319 + coord]</c> (<c>V[110..119]</c>).
    /// </summary>
    private static short ResolveRetailPathCoordinate(ScriptContext context, short rawCoord)
    {
        if (rawCoord <= -200 && rawCoord >= -209)
        {
            int regIdx = 319 + rawCoord;
            if (regIdx >= 0 && regIdx < context.Variables.Count)
                return (short)context.Variables[regIdx];
        }
        return rawCoord;
    }

    private void OpWarp(ScriptContext context)
    {
        short stageModule = context.Reader.ReadInt16();
        short mapSlice = context.Reader.ReadInt16();
        short x = context.Reader.ReadInt16();
        short y = context.Reader.ReadInt16();
        short z = context.Reader.ReadInt16();
        short rotation = context.Reader.ReadInt16();
        // SCUS_972.03 0x001749B0..0x001749F8: mapSlice <= -200 reads V[319 + mapSlice].
        if (mapSlice <= -200)
        {
            int sliceReg = 319 + mapSlice;
            if (sliceReg >= 0 && sliceReg < context.Variables.Count)
                mapSlice = (short)context.Variables[sliceReg];
        }
        // SCUS_972.03 0x001749FC..0x00174A5C: -230 <= rotation <= -200 reads (x, y, z) from V[idx], V[idx-1], V[idx-2].
        if (rotation is >= -230 and <= -200)
        {
            int posReg = 319 + rotation;
            if (posReg >= 2 && posReg < context.Variables.Count)
            {
                x = (short)context.Variables[posReg];
                y = (short)context.Variables[posReg - 1];
                z = (short)context.Variables[posReg - 2];
            }
        }
        // SCUS_972.03 0x00174A68..0x00174B2C: stageModule == -2 restores the saved Overworld/return warp destination.
        if (stageModule == -2 && _world?.SavedWarpReturn is { } ret)
        {
            stageModule = ret.StageModule;
            mapSlice = ret.MapSlice;
            x = ret.X;
            y = ret.Y;
            z = ret.Z;
            rotation = ret.Rotation;
        }
        PendingWarp = new Wild3EventWarp(stageModule, mapSlice, x, y, z, rotation);
        context.Host.ChangeScene($"stage:{stageModule}:{mapSlice}");
        context.Wait();
    }

    private void OpPlace(ScriptContext context)
    {
        short actorId = ResolveRetailOpcodeActorId(context, context.Reader.ReadInt16());
        short x = context.Reader.ReadInt16();
        short y = context.Reader.ReadInt16();
        short z = context.Reader.ReadInt16();
        short rotX = context.Reader.ReadInt16();
        short rotY = context.Reader.ReadInt16();
        short rotZ = context.Reader.ReadInt16();
        short flags = context.Reader.ReadInt16();

        // SCUS_972.03 0x00174E3C..0x00174FE8:
        // -3 on x restores actor initial spawn (X,Y,Z); -3 on rotY restores actor initial yaw;
        // -2 on any position/rotation component copies Player Actor 0's current value.
        if (x == -3 && actorId >= 0 && actorId < _actorHasInitialPosition.Length && _actorHasInitialPosition[actorId])
        {
            var initPos = _actorInitialPositions[actorId];
            x = (short)MathF.Round(initPos.X);
            y = (short)MathF.Round(initPos.Y);
            z = (short)MathF.Round(initPos.Z);
        }
        else
        {
            var p0 = _actorPositions[0];
            if (x == -2) x = (short)MathF.Round(p0.X);
            if (y == -2) y = (short)MathF.Round(p0.Y);
            if (z == -2) z = (short)MathF.Round(p0.Z);
        }
        if (rotY == -3 && actorId >= 0 && actorId < _actorHasInitialPosition.Length && _actorHasInitialPosition[actorId])
        {
            rotY = (short)_actorInitialFacings[actorId];
        }
        else
        {
            var e0 = _actorEulerRad[0];
            if (rotX == -2) rotX = (short)MathF.Round(e0.X * 2048f / MathF.PI);
            if (rotY == -2) rotY = (short)_actorFacings[0];
            if (rotZ == -2) rotZ = (short)MathF.Round(e0.Z * 2048f / MathF.PI);
        }

        _placedActors.Add(new Wild3EventActorPlacement(actorId, x, y, z, rotX, rotY, rotZ, flags));
        if (actorId >= 0 && actorId < _actorVisible.Length) _actorVisible[actorId] = true;
        if (actorId >= 0 && actorId < _actorPositions.Length)
        {
            // SCUS_972.03 0x0017500C..0x00175118: -1 preserves each individual position/rotation component.
            var cur = _actorPositions[actorId];
            float nx = x == -1 ? cur.X : x;
            float ny = y == -1 ? cur.Y : y;
            float nz = z == -1 ? cur.Z : z;
            _actorPositions[actorId] = (nx, ny, nz);

            var curE = _actorEulerRad[actorId];
            float nrx = rotX == -1 ? curE.X : rotX * MathF.PI / 2048f;
            float nry = rotY == -1 ? curE.Y : rotY * MathF.PI / 2048f;
            float nrz = rotZ == -1 ? curE.Z : rotZ * MathF.PI / 2048f;
            _actorEulerRad[actorId] = (nrx, nry, nrz);
            if (rotY != -1) _actorFacings[actorId] = rotY;

            if (!_actorHasInitialPosition[actorId])
            {
                _actorInitialPositions[actorId] = (nx, ny, nz);
                _actorInitialFacings[actorId] = _actorFacings[actorId];
                _actorHasInitialPosition[actorId] = true;
            }
        }
        context.Host.PlaceActor(new WildArmsActorPlacement(actorId, x, y, z, rotX, rotY, rotZ, flags));
    }

    /// <summary>
    /// Starts a battle: a formation, an arena and a mode byte. The executable's handler (0x176940) hands all three
    /// to its battle setup whatever the mode; mode 255 only skips its call of hook 2043 first, and it returns -1, which
    /// stops the script for the frame. Gob's Hideout's
    /// ambush is formation 18 in arena 6 with mode 0, and every dungeon names one battle with mode 0.
    /// </summary>
    private void OpEffectBattle(ScriptContext context)
    {
        short id = context.Reader.ReadInt16();
        short param = context.Reader.ReadInt16();
        byte mode = context.Reader.ReadByte();
        LastEffectOrBattle = id;
        var eff = new WildArmsScriptEffect(id, param, mode);
        LastScriptEffect = eff;
        // SCUS_972.03 0x17699C..0x1769A8: set retail game flag 2043 whenever mode != 255.
        if (mode != 255)
            context.Host.SetGameValue(Wild3World.BattleStartedFlag, 1);
        context.Host.TriggerEffect(eff);
        if (id >= 0)
            context.Host.StartBattle(id, param);
        // the handler returns -1 and the script yields there: the ambush's after-battle code (0x7A850F) fades the room
        // back in and Virginia speaks only once the battle is over, as in the longplay (10:17)
        WaitMode = 0;
        WaitFrames = 1;
        context.Wait();
    }

    private void OpPushArg(ScriptContext context)
    {
        _args.Add(EvalExpr(context));
    }

    private void OpArgsBegin(ScriptContext context)
    {
        _argFrames.Add(_args.Count);
    }

    private void OpArgsEnd(ScriptContext context)
    {
        if (_argFrames.Count > 0)
        {
            int target = _argFrames[^1];
            _argFrames.RemoveAt(_argFrames.Count - 1);
            if (target < _args.Count) _args.RemoveRange(target, _args.Count - target);
        }
    }

    private void OpActorAnim(ScriptContext context)
    {
        short actor = ResolveRetailActiveLeaderActorId(context.Reader.ReadInt16());
        short animId = context.Reader.ReadInt16();
        short flags = context.Reader.ReadInt16();
        var anim = new WildArmsActorAnimation(actor, animId, flags);
        LastActorAnimation = anim;
        if (actor >= 0 && actor < _actorAnims.Length) _actorAnims[actor] = animId;
        context.Host.PlayActorAnimation(anim);
    }

    private void OpSceneTint(ScriptContext context)
    {
        short fromR = context.Reader.ReadInt16();
        short fromG = context.Reader.ReadInt16();
        short fromB = context.Reader.ReadInt16();
        short toR = context.Reader.ReadInt16();
        short toG = context.Reader.ReadInt16();
        short toB = context.Reader.ReadInt16();
        short durationOrSpeed = context.Reader.ReadInt16();
        var tint = new WildArmsSceneTint(fromR, fromG, fromB, toR, toG, toB, durationOrSpeed);
        LastSceneTint = tint;
        _sceneTintFramesRemaining = Math.Max(0, (int)durationOrSpeed);
        context.Host.SetSceneTint(tint);
    }

    private void OpActorShow(ScriptContext context)
    {
        short actor = ResolveRetailOpcodeActorId(context, context.Reader.ReadInt16());
        if (actor >= 0 && actor < _actorVisible.Length) _actorVisible[actor] = true;
        context.Host.SetActorVisible(actor, true);
    }

    private void OpActorHide(ScriptContext context)
    {
        short actor = ResolveRetailOpcodeActorId(context, context.Reader.ReadInt16());
        if (actor >= 0 && actor < _actorVisible.Length) _actorVisible[actor] = false;
        context.Host.SetActorVisible(actor, false);
    }

    private void OpActorLook(ScriptContext context)
    {
        // SCUS_972.03 0x00176E60..0x00177094: opcode 0x20 copies target's 3D position (0x1C0/0x20)
        // and rotation (0x1B0/0x10) directly onto actor.
        short actor = ResolveRetailOpcodeActorId(context, context.Reader.ReadInt16());
        short target = ResolveRetailOpcodeActorId(context, context.Reader.ReadInt16());
        if (actor >= 0 && actor < _actorPositions.Length && target >= 0 && target < _actorPositions.Length)
        {
            _actorPositions[actor] = _actorPositions[target];
            _actorEulerRad[actor] = _actorEulerRad[target];
            _actorFacings[actor] = _actorFacings[target];
        }
        context.Host.LookActorAt(actor, target);
    }

    private void OpActorPath(ScriptContext context)
    {
        short actor = ResolveRetailActiveLeaderActorId(ResolveRetailOpcodeActorId(context, context.Reader.ReadInt16()));
        var steps = new List<WildArmsPathStep>();
        int destX = 0;
        int destZ = 0;
        int speed = 0;
        bool moved = false;
        while (context.Reader.Remaining >= 2)
        {
            short cmd = context.Reader.ReadInt16();
            if (cmd is -1 or -2) break;
            switch (cmd)
            {
                case -11:
                    if (context.Reader.Remaining < 2) break;
                    steps.Add(new WildArmsPathStep(WildArmsPathStepKind.PlayAnimation, context.Reader.ReadInt16()));
                    break;
                case -12:
                {
                    if (context.Reader.Remaining < 8) break;
                    short x = context.Reader.ReadInt16();
                    short y = context.Reader.ReadInt16();
                    short z = context.Reader.ReadInt16();
                    short frames = context.Reader.ReadInt16();
                    steps.Add(new WildArmsPathStep(WildArmsPathStepKind.Move, x, y, z, frames));
                    break;
                }
                case -13:
                    // SCUS_972.03 0x00176588..0x001765A8 & 0x0013DDA4: wait for N frames.
                    if (context.Reader.Remaining < 2) break;
                    steps.Add(new WildArmsPathStep(WildArmsPathStepKind.SetTiming, context.Reader.ReadInt16()));
                    break;
                case -14:
                    steps.Add(new WildArmsPathStep(WildArmsPathStepKind.WaitComplete, 0));
                    break;
                case -15:
                {
                    // SCUS_972.03 0x0013DB10..0x0013DD38 & 0x001763BC..0x00176574: move to (X,Y,Z) at speed/100 units/frame
                    // with indirect registers (-209..-200 -> V[319+c]) and -1 axis preservation.
                    if (context.Reader.Remaining < 8) break;
                    short x = ResolveRetailPathCoordinate(context, context.Reader.ReadInt16());
                    short y = ResolveRetailPathCoordinate(context, context.Reader.ReadInt16());
                    short z = ResolveRetailPathCoordinate(context, context.Reader.ReadInt16());
                    short moveSpeed = context.Reader.ReadInt16();
                    steps.Add(new WildArmsPathStep(WildArmsPathStepKind.MoveAtSpeed, x, y, z, moveSpeed));
                    break;
                }
                case -18:
                {
                    if (context.Reader.Remaining < 8) break;
                    short rx = context.Reader.ReadInt16();
                    short ry = context.Reader.ReadInt16();
                    short rz = context.Reader.ReadInt16();
                    short frames = context.Reader.ReadInt16();
                    steps.Add(new WildArmsPathStep(WildArmsPathStepKind.Rotate, rx, ry, rz, frames));
                    break;
                }
                case -17:
                    if (context.Reader.Remaining < 2) break;
                    steps.Add(new WildArmsPathStep(WildArmsPathStepKind.WaitBeat, context.Reader.ReadInt16()));
                    break;
                case -19:
                case -20:
                case -21:
                case -22:
                    // SCUS_972.03 0x0013D8B0..0x0013DA1C: -19 sets facial expression (0x1E0810/0x1E08E0),
                    // -20 sets actor flag bit 4, -21 queries actor state, -22 hides actor (350(actor)=1).
                    if (context.Reader.Remaining < 2) break;
                    steps.Add(new WildArmsPathStep(WildArmsPathStepKind.SetMode, cmd, context.Reader.ReadInt16()));
                    break;
                default:
                {
                    if (context.Reader.Remaining < 6) break;
                    short x = cmd;
                    short y = context.Reader.ReadInt16();
                    short z = context.Reader.ReadInt16();
                    short spd = context.Reader.ReadInt16();
                    steps.Add(new WildArmsPathStep(WildArmsPathStepKind.Waypoint, x, y, z, spd));
                    destX = x;
                    destZ = z;
                    speed = spd;
                    moved = true;
                    break;
                }
            }
        }
        if (steps.Count > 0)
            context.Host.StartActorTrack(new WildArmsActorTrack(actor, steps));
        if (moved && actor >= 0)
            context.Host.MoveActor(actor, new WildArmsMove(actor, destX, destZ, speed, false));
    }

    private void OpPlaySfx(ScriptContext context)
    {
        // SCUS_972.03 0x00176850..0x00176880 -> 0x001A0940:
        // 3 operand bytes form 24-bit retail SFX command word: b0 | (b1 << 8) | (b2 << 16).
        // Low 17 bits carry the bank-tagged / stage Header[4] SFX ID (0x8000/0x4000/0x2000/0x1000/0x0001xxxx);
        // bit 0x80 in b2 (0x00800000) stops the SFX.
        byte b0 = context.Reader.ReadByte();
        byte b1 = context.Reader.ReadByte();
        byte b2 = context.Reader.ReadByte();
        int sfxId = b0 | (b1 << 8) | ((b2 & 0x01) << 16);
        if ((b2 & 0x80) != 0)
            context.Host.StopSound(new WildArmsSound(0, sfxId, 0, 0));
        else
            context.Host.PlaySound(new WildArmsSound(0, sfxId, 127, 0));
    }

    private void OpPlayBgm(ScriptContext context)
    {
        // SCUS_972.03 0x001768A0..0x00176934 + 0x001A0480..0x001A0674:
        // 3 operand bytes form 24-bit command word: b0 | (b1 << 8) | (b2 << 16).
        // b0 == 0xFF reloads V[110]; (cmd & 0x00020000) != 0 records V[110] without playing;
        // (cmd & 0x00EC0000) == 0 stores cmd into V[110]; b2 flags 0x80/0x08 stop and 0x40/0x20 fade out.
        byte b0 = context.Reader.ReadByte();
        byte b1 = context.Reader.ReadByte();
        byte b2 = context.Reader.ReadByte();
        int cmd = b0 | (b1 << 8) | (b2 << 16);
        if (b0 == 0xFF)
        {
            int saved = Wild3World.StageBgmRegister < context.Variables.Count
                ? context.Variables[Wild3World.StageBgmRegister]
                : 0;
            if (saved > 0) cmd = saved;
            else if (_previousBgmId > 0) cmd = _previousBgmId;
        }

        if ((cmd & 0x00020000) == 0 && cmd != 0xFF)
        {
            int trackId = cmd & 0xFF;
            bool isStop = (cmd & 0x00880000) != 0;
            bool isFastFade = (cmd & 0x00400000) != 0;
            bool isSlowFade = (cmd & 0x00200000) != 0;
            if (isStop || isFastFade || isSlowFade || trackId == 0)
            {
                if (CurrentBgmId > 0) _previousBgmId = CurrentBgmId;
                CurrentBgmId = 0;
                int fadeTicks = isFastFade ? 30 : isSlowFade ? 60 : (b1 > 0 ? Math.Clamp((int)b1, 0, 63) : 0);
                context.Host.StopSound(new WildArmsSound(1, 0, 0, fadeTicks));
            }
            else if (trackId < Wild3BgmArchive.TrackCount)
            {
                if (CurrentBgmId > 0) _previousBgmId = CurrentBgmId;
                CurrentBgmId = trackId;
                _world?.UnlockMusicBoxTrack(trackId);
                context.Host.PlaySound(new WildArmsSound(1, trackId, 127, b1 > 0 ? Math.Clamp((int)b1, 0, 63) : 0));
            }
        }

        if ((cmd & 0x00EC0000) == 0 && (cmd & 0xFF) != 0 && (cmd & 0xFF) != 0xFF)
        {
            if (Wild3World.StageBgmRegister < context.Variables.Count)
                context.Variables[Wild3World.StageBgmRegister] = cmd;
            if (_world is not null && Wild3World.StageBgmRegister < _world.ScriptRegisters.Count)
                _world.ScriptRegisters[Wild3World.StageBgmRegister] = cmd;
        }
    }

    private void OpActorFace(ScriptContext context)
    {
        // Retail SCUS_972.03 0x00176A90: sets the actor's animated 64x64 facial expression sequence (0..19),
        // dispatching Drifters (actor <= 0) to 0x001E0810 (0x00349640..0x00389640) and NPCs to 0x001E08E0 (Block 19).
        short actor = context.Reader.ReadInt16();
        short expressionSequence = context.Reader.ReadInt16();
        _actorExpressions[actor] = expressionSequence;
        context.Host.SetActorExpression(actor, expressionSequence);
    }

    private void OpScreenOverlay(ScriptContext context)
    {
        short alpha = context.Reader.ReadInt16();
        short x = context.Reader.ReadInt16();
        short y = context.Reader.ReadInt16();
        short width = context.Reader.ReadInt16();
        short height = context.Reader.ReadInt16();
        var overlay = new WildArmsScreenOverlay(alpha, x, y, width, height);
        ActiveScreenOverlay = overlay;
        context.Host.SetScreenOverlay(overlay);
    }

    private void OpSubsystem(ScriptContext context)
    {
        int subsysId = context.Variables.Count > 0 ? context.Variables[0] : _accumulator;
        LastSubsystem = subsysId;
        context.Host.InvokeSubsystem(subsysId);
        // the retail handler gives the subsystem the frame and yields; the host holds the script while it is open
        context.Wait();
    }

    /// <summary>The arena number that names the battle map of the room a battle comes in.</summary>
    public const int RoomBattleMap = 9998;
    /// <summary>The arena number that requests a random room formation and room battle map (<c>SCUS_972.03 0x1769D8</c>).</summary>
    public const int RandomBattleMap = 9999;
    /// <summary>Retail script variable <c>V[125]</c> (<c>SCUS_972.03 0x0066B464</c>) carrying the triggering Field Tool ID (<c>0..11</c>), Circle/Contact (<c>10</c>), Thrown Crate (<c>100</c>), or Key Item ID (e.g. Duplicator <c>26</c>).</summary>
    public const int TriggerToolRegister = 125;
    /// <summary>Retail <c>V[125]</c> value written on Circle-button or walk-on contact event launch (<c>SCUS_972.03 0x178508</c>).</summary>
    public const int TriggerInteractionAction = 10;
    /// <summary>Retail script register <c>V[122]</c> (<c>SCUS_972.03 0x0017756C</c>: <c>-19368(0x67)</c>) cleared to <c>0</c> on every <c>StartEvent</c>.</summary>
    public const int EventStatusRegister = 122;
    /// <summary>Retail <c>0x001774A0</c> event trigger flags cleared on every event start (<c>SCUS_972.03 0x00177564..0x0017759C</c>).</summary>
    public const int EventTriggerFlagTalk = 2000;
    public const int EventTriggerFlagChest = 2001;
    public const int EventTriggerFlagKeyItem = 2002;
    public const int EventTriggerFlagFieldTool = 2003;
    public const int EventTriggerFlagSpecial = 2006;
    /// <summary>Retail Overworld Lombardia homing Dragon Cannon hit trigger flag (<c>SCUS_972.03 0x001ECC94 / 0x001ECCC8 / 0x001ECCF4</c>).</summary>
    public const int EventTriggerFlagLombardiaShot = 2031;
    /// <summary>Retail <c>V[125]</c> value written when a lifted crate/object strikes a tool-reactive actor (<c>SCUS_972.03 0x230D60</c>).</summary>
    public const int TriggerThrownCrateAction = 100;

    private void GiveItemStackFromHook(ScriptContext context, int itemId, int quantity, bool force)
    {
        bool ok;
        if (_world is not null)
        {
            ok = _world.TryGiveItemStack(itemId, quantity, force);
        }
        else if (itemId >= 0 && itemId < _localItems.Length && quantity > 0)
        {
            int held = _localItems[itemId];
            if (!force && held + quantity > 99) ok = false;
            else { _localItems[itemId] = Math.Min(99, held + quantity); ok = true; }
        }
        else
        {
            ok = false;
        }
        if (!force && context.Variables.Count > 9)
            context.Variables[9] = ok ? 1 : 0;
    }

    /// <summary>
    /// Retail opcode <c>0x22</c> (<c>SCUS_972.03 0x177250</c>): selects a battle action ID (table <c>0x00468950</c>)
    /// for an in-cutscene battle animation demo (e.g. Lock On tutorial #389, Lombardia #117); does not start a full
    /// encounter.
    /// </summary>
    private void OpBattleFormation(ScriptContext context)
    {
        short actionId = context.Reader.ReadInt16();
        LastEffectOrBattle = actionId;
        LastScriptBattleAction = actionId;
        if (actionId >= 0)
            context.Host.TriggerEffect(new WildArmsScriptEffect(actionId, 0, 0x22));
    }

    /// <summary>
    /// Retail opcode <c>0x23</c> (<c>SCUS_972.03 0x1772E0</c>): triggers the scripted in-cutscene battle action set by
    /// <c>0x22</c> with <c>(caster, target0, target1, target2, target3)</c>, counting active non-<c>-1</c> targets.
    /// </summary>
    private void OpPartyRoster(ScriptContext context)
    {
        short caster = context.Reader.ReadInt16();
        short t0 = context.Reader.ReadInt16();
        short t1 = context.Reader.ReadInt16();
        short t2 = context.Reader.ReadInt16();
        short t3 = context.Reader.ReadInt16();
        int targetCount = 1 + (t1 != -1 ? 1 : 0) + (t2 != -1 ? 1 : 0) + (t3 != -1 ? 1 : 0);
        LastScriptActionCaster = caster;
        LastScriptActionTargetCount = targetCount;
        var roster = new WildArmsPartyRoster(caster, t0, t1, t2, t3);
        LastPartyRoster = roster;
        context.Host.TriggerEffect(new WildArmsScriptEffect(LastScriptBattleAction, targetCount, 0x23));
    }

    /// <summary>Reads the digits of a <c>&lt;04&gt;</c> name and gives the name: person N is entry 8 + N.</summary>
    private string PersonName(ReadOnlySpan<byte> text, ref int at)
    {
        int number = 0;
        while (at < text.Length && text[at] >= (byte)'0' && text[at] <= (byte)'9')
        {
            number = number * 10 + (text[at] - (byte)'0');
            at++;
        }
        return _world?.NpcName(number) ?? _catalog?.ResolveSpeakerName(Wild3Catalog.PeopleNameBase + number) ?? "";
    }

    private string DecodeEventText(ScriptContext context, ReadOnlySpan<byte> text, out string? inlineSpeaker, out int autoAdvanceFrames, out int bust, out int choice, out List<int>? pageHolds)
    {
        inlineSpeaker = null;
        autoAdvanceFrames = 0;
        bust = -1;
        choice = 0;
        pageHolds = null;
        var builder = new StringBuilder(text.Length);
        int at = 0, pageStart = 0, pageHold = 0;
        while (at < text.Length)
        {
            byte c = text[at];
            switch (c)
            {
                case Wild3EventRecord.LineBreak:
                case Wild3EventRecord.SpeakerBreak:
                    builder.Append('\n');
                    at++;
                    break;
                case Wild3EventRecord.ParagraphBreak:
                    builder.Append('\n').Append('\n');
                    at++;
                    break;
                case Wild3EventRecord.RunStart: // 0x16 + colour digit
                    at += at + 1 < text.Length ? 2 : 1;
                    break;
                case Wild3EventRecord.TextTag:  // 0x06 + 1..N ASCII parameter digits (speed/pause/portrait)
                    at++;
                    while (at < text.Length && text[at] >= (byte)'0' && text[at] <= (byte)'9') at++;
                    break;
                case 0x02: // Retail inline substitution: 0x02 '0' = party leader name, 0x02 '1'..'9' = script variable V[slot]
                    if (at + 1 < text.Length)
                    {
                        byte slot = text[at + 1];
                        if (slot == '0' && _world is { Party.Count: > 0 })
                            builder.Append(_world.Party[Math.Clamp(_world.ActiveLeaderIndex, 0, _world.Party.Count - 1)].Name);
                        else if (slot == '0' && _catalog is { PartyNames.Count: > 0 })
                            builder.Append(_catalog.PartyNames[0]);
                        else if (slot >= (byte)'1' && slot <= (byte)'9')
                        {
                            int varIndex = slot - (byte)'0';
                            int val = varIndex < context.Variables.Count ? context.Variables[varIndex] : _accumulator;
                            if (val == 0 && _accumulator != 0) val = _accumulator;
                            builder.Append(val);
                        }
                        else
                        {
                            builder.Append(_accumulator);
                        }
                        at += 2;
                    }
                    else
                    {
                        at++;
                    }
                    break;
                case 0x01: // 0x01 + digit: a line the stage module's own code writes into the window
                    at += at + 1 < text.Length ? 2 : 1;
                    break;
                case Wild3EventRecord.WindowTag: // 0x03 + digit: the name of that Drifter (0 Virginia, 1 Jet, 2 Clive, 3 Gallows)
                    if (at + 1 < text.Length && text[at + 1] >= (byte)'0' && text[at + 1] <= (byte)'9')
                    {
                        int drifter = text[at + 1] - (byte)'0';
                        if (_world?.DrifterName(drifter) is { } given) builder.Append(given);
                        else if (_catalog is { } names && drifter < names.PartyNames.Count) builder.Append(names.PartyNames[drifter]);
                        at += 2;
                    }
                    else
                    {
                        at++;
                    }
                    break;
                case 0x05: // <05>D: retail item name substitution from script variable V[D] (607x across all 78 stages)
                    if (at + 1 < text.Length && text[at + 1] >= (byte)'0' && text[at + 1] <= (byte)'9')
                    {
                        int varIndex = text[at + 1] - (byte)'0';
                        int itemId = varIndex < context.Variables.Count ? context.Variables[varIndex] : _accumulator;
                        if (_catalog is not null && itemId >= 0 && itemId < _catalog.ItemNames.Count && _catalog.ItemNames[itemId].Length > 0)
                            builder.Append(_catalog.ItemNames[itemId]);
                        else
                            builder.Append($"Item #{itemId}");
                        at += 2;
                    }
                    else
                    {
                        at++;
                    }
                    break;
                case 0x0A: // <0A>D: retail DualShock 2 button prompt (0=Triangle, 1=Square, 2=Circle, 3=Cross, 4=L1, 5=L2, 6=R1, 7=R2, 8=Select, 9=Start)
                    if (at + 1 < text.Length && text[at + 1] >= (byte)'0' && text[at + 1] <= (byte)'9')
                    {
                        int btn = text[at + 1] - (byte)'0';
                        builder.Append(btn switch
                        {
                            0 => "Triangle",
                            1 => "Square",
                            2 => "Circle",
                            3 => "Cross",
                            4 => "L1",
                            5 => "L2",
                            6 => "R1",
                            7 => "R2",
                            8 => "Select",
                            9 => "Start",
                            _ => "",
                        });
                        at += 2;
                    }
                    else
                    {
                        at++;
                    }
                    break;
                case 0x0E: // Inline emphasis / highlight delimiter
                case 0x17: // Inline center-align marker
                    at++;
                    break;
                case 0x10:
                    // the window clears and the next page follows once this one's holds have run: Baskar's narration
                    // ("Virginia Maxwell, age eighteen." <10> "Her life and the village…") turns its pages so. Before
                    // an '@' the quote opens the page itself, past any tag with digits between them (room 7's
                    // "@Yikes...<12><10><1F>00001@Rusty hinges").
                    at++;
                    int next = at;
                    while (next < text.Length && text[next] is 0x19 or 0x1D or 0x1F or 0x09)
                    {
                        next++;
                        while (next < text.Length && text[next] >= (byte)'0' && text[next] <= (byte)'9') next++;
                    }
                    if (next < text.Length && text[next] != (byte)'@' && !string.IsNullOrWhiteSpace(builder.ToString(pageStart, builder.Length - pageStart)))
                    {
                        builder.Append('\f');
                        pageStart = builder.Length;
                        (pageHolds ??= []).Add(pageHold);
                        pageHold = 0;
                    }
                    break;
                case 0x1C: // Inline speaker name header override (e.g. <1C>Robber<11>)
                    at++;
                    {
                        var spk = new StringBuilder(24);
                        while (at < text.Length
                            && text[at] != Wild3EventRecord.LineBreak
                            && text[at] != Wild3EventRecord.SpeakerBreak
                            && text[at] != Wild3EventRecord.ParagraphBreak)
                        {
                            byte sc = text[at];
                            if (((sc >= 0x81 && sc <= 0x9F) || (sc >= 0xE0 && sc <= 0xFC)) && at + 1 < text.Length)
                            {
                                spk.Append(DecodeShiftJis((ushort)((sc << 8) | text[at + 1])));
                                at += 2;
                            }
                            else if (sc == 0x04)
                            {
                                at++;
                                spk.Append(PersonName(text, ref at));
                            }
                            else if (sc == 0x19 || sc == 0x1D || sc == 0x1F)
                            {
                                at++;
                                while (at < text.Length && text[at] >= (byte)'0' && text[at] <= (byte)'9') at++;
                            }
                            else
                            {
                                if (sc >= 0x20) spk.Append((char)sc);
                                at++;
                            }
                        }
                        if (at < text.Length && (text[at] == Wild3EventRecord.LineBreak || text[at] == Wild3EventRecord.SpeakerBreak))
                            at++;
                        string trimmedSpk = spk.ToString().Trim();
                        bool hasLetter = false;
                        foreach (char ch in trimmedSpk) if (char.IsLetter(ch)) { hasLetter = true; break; }
                        if (hasLetter) inlineSpeaker = trimmedSpk;
                    }
                    break;
                case 0x04: // <04>NNN: the name of person NNN of Filgaia
                    at++;
                    builder.Append(PersonName(text, ref at));
                    break;
                case 0x1D: // <1D>NNN: the bust drawn in the window, a Drifter's below 100 and the stage's own person's from 100
                {
                    at++;
                    int number = 0, digits = 0;
                    while (at < text.Length && text[at] >= (byte)'0' && text[at] <= (byte)'9') { number = number * 10 + (text[at] - (byte)'0'); at++; digits++; }
                    if (digits > 0) bust = number;
                    break;
                }
                case 0x1F: // Inline voice/portrait ID (<1F>NNNNN, e.g. <1F>00305)
                    at++;
                    while (at < text.Length && text[at] >= (byte)'0' && text[at] <= (byte)'9') at++;
                    break;
                case 0x09: // Inline auto-advance frame count (<09>NNNN)
                case 0x19: // Inline frame pause (<19>NN, e.g. <19>60)
                {
                    at++;
                    int num = 0;
                    while (at < text.Length && text[at] >= (byte)'0' && text[at] <= (byte)'9')
                    {
                        num = num * 10 + (text[at] - (byte)'0');
                        at++;
                    }
                    autoAdvanceFrames += num;
                    pageHold += num;
                    break;
                }
                case ChoiceTag: // <13>N: the text asks a question; N answers are listed in it, and 9 asks Yes or No
                    at++;
                    if (at < text.Length && text[at] >= (byte)'0' && text[at] <= (byte)'9') choice = text[at++] - (byte)'0';
                    break;
                case 0x14: // Inline auto-close/continue marker (195x across stages)
                case 0x15: // Inline auto-close/continue marker
                    at++;
                    if (autoAdvanceFrames == 0) autoAdvanceFrames = 120;
                    break;
                case 0x1E: // <1E>NNNN: inline notice/chime SFX ID (209x across stages, e.g. <1E>0170*Gimel Coins...)
                {
                    at++;
                    int sfxId = 0, digits = 0;
                    while (at < text.Length && digits < 4 && text[at] >= (byte)'0' && text[at] <= (byte)'9')
                    {
                        sfxId = sfxId * 10 + (text[at] - (byte)'0');
                        at++;
                        digits++;
                    }
                    if (digits > 0)
                        context.Host.PlaySound(new WildArmsSound(0, sfxId, 127, 0));
                    break;
                }
                default:
                    if (((c >= 0x81 && c <= 0x9F) || (c >= 0xE0 && c <= 0xFC)) && at + 1 < text.Length)
                    {
                        ushort sjis = (ushort)((c << 8) | text[at + 1]);
                        builder.Append(DecodeShiftJis(sjis));
                        at += 2;
                    }
                    else if (c == (byte)'\\' && at + 1 < text.Length && text[at + 1] is (byte)'(' or (byte)')')
                    {
                        // an escaped parenthesis is drawn as one; a bare one is the corner brackets of a title
                        builder.Append(text[at + 1] == (byte)'(' ? '\uFF08' : '\uFF09');
                        at += 2;
                    }
                    else
                    {
                        if (c >= 0x20) builder.Append((char)c);
                        at++;
                    }
                    break;
            }
        }
        pageHolds?.Add(pageHold);
        // '@' opens a page drawn under the opening corner quote, with a speaker or without (the book's pages in d01),
        // and stays for the field to draw; '*' opens a notice and is drawn as it is
        return builder.ToString();
    }

    private static string DecodeShiftJis(ushort sjis)
    {
        if (sjis >= 0x824F && sjis <= 0x8258) return ((char)('0' + (sjis - 0x824F))).ToString();
        if (sjis >= 0x8260 && sjis <= 0x8279) return ((char)('A' + (sjis - 0x8260))).ToString();
        if (sjis >= 0x8281 && sjis <= 0x829A) return ((char)('a' + (sjis - 0x8281))).ToString();
        return sjis switch
        {
            0x8140 => " ",
            0x8141 => ",",
            0x8142 => ".",
            0x8143 => ",",
            0x8144 => ".",
            0x8145 => ".",
            0x8146 => ":",
            0x8147 => ";",
            0x8148 => "?",
            0x8149 => "!",
            0x815B => "-",
            0x815C => "-",
            0x815D => "-",
            0x815E => "/",
            0x8160 => "~",
            0x8163 => "...",
            0x8164 => "..",
            0x8165 => "'",
            0x8166 => "'",
            0x8167 => "\"",
            0x8168 => "\"",
            0x8169 => "(",
            0x816A => ")",
            0x816D => "[",
            0x816E => "]",
            0x8175 => "\"",
            0x8176 => "\"",
            0x8179 => "[",
            0x817A => "]",
            0x817B => "+",
            0x817C => "-",
            0x817E => "x",
            0x8181 => "=",
            0x8193 => "%",
            0x8194 => "#",
            0x8195 => "&",
            0x8196 => "*",
            0x8199 => "*",
            0x819A => "*",
            0x81F4 => "~",
            _ => " ",
        };
    }
}
