# The game, in Godot

The basketball game proper, in Godot 4.7 with C#. The JavaScript in `sim/` and `prototype/` is where the model was
worked out; this is a port of it, written for any number of players and a full court from the start.

## Running it

You need the **.NET build** of Godot 4.7.2 or later and the .NET 8 SDK.

1. Open `godot/game/project.godot` in the editor (it builds the C# the first time).
2. Press play.

Right now it is one player alone with the ball on a full court: move, dribble, gather, pivot, post up, jump and
shoot, with the shot meter. No defenders, passing or rules yet.

| | Controller | Mouse and keys |
|---|---|---|
| Move | Left stick | WASD |
| Ball hand; the ball on a finish | Right stick | Mouse |
| Jump; let go to shoot | RT | Left button |
| Dribble / gather | LB | Shift |
| Post up | LT | Space |
| Camera | Y | C |
| New game | Start | N |

Whichever of the two was used last is the one read; the top-left corner says which, and names the controller.

## Layout

- `Sim/` — the game itself, a plain .NET library with no Godot in it. `Game.Step(inputs)` advances every player one
  tick (1/120 s) from one `PlayerInput` each. Each player's state is kept in the view of the basket they attack, so
  both ends of the court share one set of rules.
- `Sim.Tests/` — xUnit. `dotnet test` from `godot/`. Most tests replay traces in `Sim.Tests/Traces/` written by the
  JavaScript sim (`node tools/export-traces.js`, `export-traces-bodies.js`, `export-traces-game.js`) and require the
  C# to give the same numbers, tick for tick.
- `game/` — the Godot project: input, drawing, camera, HUD. Nothing about how basketball works lives here.

`Sim/JsMath.cs` holds the sim's own sin, cos, atan2, exp, log and hypot: the same as Node's, so the C# matches the
JavaScript to the last bit, and so every machine in an online game works out the same flight.
