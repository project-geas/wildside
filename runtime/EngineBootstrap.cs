// SPDX-License-Identifier: AGPL-3.0-only
using Godot;

namespace Wol.Games.Wild3.Runtime;

/// <summary>
/// Registers the separately compiled <c>WolEngine</c> binary SDK assembly with Godot's C# script bridge before
/// engine autoloads (<c>DisplaySettings</c>, <c>SceneManager</c>, <c>InputBindings</c>) are instantiated.
/// No-op when running against a local source checkout where engine scripts compile into the game assembly.
/// </summary>
public sealed partial class EngineBootstrap : Node
{
    static EngineBootstrap()
    {
        var engineAssembly = typeof(Wol.Engine.SceneManager).Assembly;
        if (engineAssembly != typeof(EngineBootstrap).Assembly)
            Godot.Bridge.ScriptManagerBridge.LookupScriptsInAssembly(engineAssembly);
    }
}
