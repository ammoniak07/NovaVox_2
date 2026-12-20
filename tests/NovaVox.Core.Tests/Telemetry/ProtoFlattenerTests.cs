using NovaVox.Core.Telemetry;
using Sc.Game.Telemetry.V1;
using Xunit;

namespace NovaVox.Core.Tests.Telemetry;

public class ProtoFlattenerTests
{
    [Fact]
    public void Flatten_ScalarAndEnumFields_ProducesOnePairPerField()
    {
        var doors = new VehicleDoorState
        {
            OpenState = VehicleDoorState.Types.DoorOpenState.Closed,
            LockState = VehicleDoorState.Types.DoorLockState.Unlocked,
        };

        var result = ProtoFlattener.Flatten(doors).ToDictionary(p => p.Path, p => p.Value);

        Assert.Equal("Closed", result["open_state"]);
        Assert.Equal("Unlocked", result["lock_state"]);
    }

    [Fact]
    public void Flatten_NestedMessageField_PrefixesPathWithParentFieldName()
    {
        var state = new VehicleState
        {
            Name = "Carrack",
            LightsEnabled = true,
            Doors = new VehicleDoorState { OpenState = VehicleDoorState.Types.DoorOpenState.Opened },
        };

        var result = ProtoFlattener.Flatten(state).ToDictionary(p => p.Path, p => p.Value);

        Assert.Equal("Carrack", result["name"]);
        Assert.Equal("true", result["lights_enabled"]);
        Assert.Equal("Opened", result["doors.open_state"]);
    }

    [Fact]
    public void Flatten_AbsentNestedMessageField_ProducesPlaceholder()
    {
        var state = new VehicleState { Name = "Carrack" };

        var result = ProtoFlattener.Flatten(state).ToDictionary(p => p.Path, p => p.Value);

        Assert.Equal("—", result["doors"]);
    }

    [Fact]
    public void Flatten_RepeatedScalarField_IndexesEachElement()
    {
        var shields = new VehicleShields { Level = 0.8f, Faces = { 0.9f, 1f, 0.75f, 1f } };

        var result = ProtoFlattener.Flatten(shields).ToDictionary(p => p.Path, p => p.Value);

        Assert.Equal("0.8", result["level"]);
        Assert.Equal("0.9", result["faces[0]"]);
        Assert.Equal("1", result["faces[1]"]);
        Assert.Equal("0.75", result["faces[2]"]);
        Assert.Equal("1", result["faces[3]"]);
    }

    [Fact]
    public void Flatten_EmptyRepeatedField_ProducesPlaceholder()
    {
        var shields = new VehicleShields { Level = 1f };

        var result = ProtoFlattener.Flatten(shields).ToDictionary(p => p.Path, p => p.Value);

        Assert.Equal("[]", result["faces"]);
    }
}
