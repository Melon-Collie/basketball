using Godot;

namespace Basketball;

public partial class Main : Node3D
{
    public override void _Ready() => GD.Print($"Basketball: sim says clamp(3, 0, 1) = {Sim.Num.Clamp(3, 0, 1)}");
}
