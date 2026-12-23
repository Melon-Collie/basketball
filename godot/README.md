# The game, in Godot

The basketball game proper, in Godot 4.7 with C#. The JavaScript in `sim/` and `prototype/` is where the model was
worked out; this is a port of it, written for any number of players and a full court from the start.

## Running it

You need the **.NET build** of Godot 4.7.2 or later and the .NET 8 SDK.

1. Open `godot/game/project.godot` in the editor (it builds the C# the first time).
2. Press play.

Right now it is a game with no rules on a full court: one to five a side, each team going at its own basket. You
control one player and everyone else plays on a stand-in (a few lines that guard a man, hold a spot, pass and
shoot now and then: a placeholder for real AI). Possession follows the ball. After a basket the other team is
simply handed it under the rim.

| | Controller | Mouse and keys |
|---|---|---|
| Move | Left stick | WASD |
| Jump | RT | Left button |
| Camera | Y | C |
| Next player | Back | Tab |
| Players a side | D-pad left / right | 1 to 5; 0 for alone |
| New game | Start | N |

| | With the ball | Without it, on offense | On defense |
|---|---|---|---|
| Right stick / mouse | The ball hand; the ball on a finish; where a pass goes | Somewhere to face | The hand. Stick at rest: hand up at the ball |
| RT / left button | Jump; let go to shoot | Jump | Jump |
| RB / right button | Pass. Tap: chest; twice: bounce; hold: lob | Call for it | Swipe at the ball |
| LB / Shift | Dribble / gather | Face the ball | Face the ball |
| LT / Space | Post up | Screen | Box out |

Whichever of the two was used last is the one read; the top-left corner says which, and names the controller.

## Looking at the figure

The players are built from plain shapes on a set of joints and are not keyed by hand: the game says where the body
and hands are, and the figure steps its feet, bends its knees, leans and reaches (`game/View/Figure/`). To look at a
movement without playing, render it as a sheet of frames, eight moments across and three views down:

    tools/render-strip.sh                 # every scenario, into godot/.preview/strips/
    tools/render-strip.sh run layup       # just these
    tools/render-strip.sh --tile=500      # bigger frames

It needs the .NET build of Godot as `$GODOT_BIN` or `godot` on the path. Scenarios are short scripts of input played
through the real game, in `game/Tools/FigureStrip.cs`.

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
