namespace RuleBreaker.Game.Presentation;

using Godot;
using RuleBreaker.Core.Input;
using RuleBreaker.Game.Theme;

/// <summary>
/// 3D Gold Coin interactable on the table (GDD "MAIN INTERACTION OBJECT").
/// Consumes <see cref="CoinFeedback"/> events from core input recognition:
/// Depress (click), Flip (double-click), Glow (hold), FollowCursor (swipe).
/// </summary>
public partial class CoinView : Node3D
{
    private MeshInstance3D _mesh = null!;
    private StandardMaterial3D _material = null!;
    private float _flipProgress = 1f;
    private float _depressTimer;
    private float _pulseTimer;
    private bool _holdingGlow;
    private Vector3 _targetOffset = Vector3.Zero;

    public override void _Ready()
    {
        _material = new StandardMaterial3D
        {
            AlbedoColor = GameTheme.Gold,
            Metallic = 0.85f,
            Roughness = 0.25f,
            EmissionEnabled = true,
            Emission = GameTheme.Gold,
            EmissionEnergyMultiplier = 0.1f,
        };

        _mesh = new MeshInstance3D
        {
            Mesh = new CylinderMesh
            {
                TopRadius = 0.55f,
                BottomRadius = 0.55f,
                Height = 0.08f,
                RadialSegments = 48,
            },
            Position = new Vector3(0f, 0.05f, 0f),
            MaterialOverride = _material,
        };
        AddChild(_mesh);
    }

    public override void _Process(double delta)
    {
        var dt = (float)delta;

        if (_depressTimer > 0f)
        {
            _depressTimer = Math.Max(0f, _depressTimer - dt);
            _mesh.Position = new Vector3(_targetOffset.X, 0.05f - 0.035f * (_depressTimer / 0.12f), _targetOffset.Z);
        }
        else
        {
            _mesh.Position = _mesh.Position.Lerp(new Vector3(_targetOffset.X, 0.05f, _targetOffset.Z), Math.Min(1f, dt * 14f));
        }

        if (_flipProgress < 1f)
        {
            _flipProgress = Math.Min(1f, _flipProgress + dt * 3.5f);
            _mesh.Rotation = new Vector3(_flipProgress * Mathf.Tau, 0f, 0f);
            _mesh.Position = new Vector3(_mesh.Position.X, 0.05f + Mathf.Sin(_flipProgress * Mathf.Pi) * 0.45f, _mesh.Position.Z);
        }

        if (_pulseTimer > 0f)
            _pulseTimer = Math.Max(0f, _pulseTimer - dt);

        var targetEmission = _holdingGlow ? 1.4f : _pulseTimer > 0f ? 2.0f : 0.1f;
        _material.EmissionEnergyMultiplier = Mathf.Lerp(_material.EmissionEnergyMultiplier, targetEmission, Math.Min(1f, dt * 12f));
    }

    public void ApplyFeedback(CoinFeedback feedback, Vector2 dragOffsetPx)
    {
        switch (feedback.Kind)
        {
            case CoinFeedbackKind.Depress:
                _depressTimer = 0.12f;
                _holdingGlow = false;
                _targetOffset = Vector3.Zero;
                break;

            case CoinFeedbackKind.Flip:
                _flipProgress = 0f;
                _holdingGlow = false;
                _targetOffset = Vector3.Zero;
                break;

            case CoinFeedbackKind.Glow:
                _holdingGlow = true;
                _material.Emission = GameTheme.Gold;
                break;

            case CoinFeedbackKind.FollowCursor:
                _holdingGlow = false;
                _targetOffset = new Vector3(
                    Mathf.Clamp(dragOffsetPx.X * 0.004f, -0.9f, 0.9f),
                    0f,
                    Mathf.Clamp(dragOffsetPx.Y * 0.004f, -0.6f, 0.6f));
                break;
        }
    }

    public void PulseCorrect()
    {
        _holdingGlow = false;
        _targetOffset = Vector3.Zero;
        _material.Emission = GameTheme.Gold;
        _pulseTimer = 0.35f;
    }

    public void FlashPenalty()
    {
        _holdingGlow = false;
        _targetOffset = Vector3.Zero;
        _material.Emission = GameTheme.BrightRed;
        _pulseTimer = 0.35f;
    }
}
