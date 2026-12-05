namespace RuleBreaker.Game.Presentation;

using Godot;
using RuleBreaker.Game.Theme;

/// <summary>
/// 2.5D psychological table stage (GDD "CAMERA SYSTEM" &amp; "ENVIRONMENT DESIGN"):
/// dark void, single illuminated table, overhead spotlight, deep-red streaming
/// tension light, and a fixed static camera at 38° that never moves (principles 55–57).
/// </summary>
public partial class WorldStage : Node3D
{
    private Camera3D _camera = null!;
    private OmniLight3D _tensionLight = null!;
    private Godot.Environment _environment = null!;

    public override void _Ready()
    {
        BuildEnvironment();
        BuildFixedCamera();
        BuildTableAndLights();
    }

    public void SetStreamingTension(double intensity)
    {
        var t = (float)Math.Clamp(intensity, 0.0, 1.0);
        _tensionLight.LightEnergy = t * 2.4f;
        _environment.BackgroundColor = GameTheme.VoidBlack.Lerp(GameTheme.DeepRed, t * 0.25f);
    }

    private void BuildEnvironment()
    {
        _environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = GameTheme.VoidBlack,
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = GameTheme.NearBlack,
            AmbientLightEnergy = 0.25f,
        };

        AddChild(new WorldEnvironment { Environment = _environment });
    }

    private void BuildFixedCamera()
    {
        // Fixed ~38° downward pitch, static for the entire run (principles 55–57).
        _camera = new Camera3D
        {
            Position = new Vector3(0f, 3.2f, 4.1f),
            Fov = 42f,
            Current = true,
        };
        AddChild(_camera);
        _camera.LookAt(new Vector3(0f, 0.15f, 0f), Vector3.Up);
    }

    private void BuildTableAndLights()
    {
        var table = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(6.5f, 0.2f, 4.2f) },
            Position = new Vector3(0f, -0.1f, 0f),
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = GameTheme.TableSurface,
                Roughness = 0.85f,
            },
        };
        AddChild(table);

        var spot = new SpotLight3D
        {
            Position = new Vector3(0f, 4.5f, 0.8f),
            LightColor = GameTheme.White,
            LightEnergy = 4.5f,
            SpotRange = 10f,
            SpotAngle = 36f,
        };
        AddChild(spot);
        spot.LookAt(Vector3.Zero, Vector3.Up);

        _tensionLight = new OmniLight3D
        {
            Position = new Vector3(0f, 2.2f, -1.8f),
            LightColor = GameTheme.DeepRed,
            LightEnergy = 0f,
            OmniRange = 9f,
        };
        AddChild(_tensionLight);
    }
}
