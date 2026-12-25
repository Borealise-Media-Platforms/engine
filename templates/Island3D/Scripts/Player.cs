using Borealise.Engine;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;

namespace {{Identifier}};

/// <summary>
/// What happens to the player. Walking, running and jumping is the engine's Walker 3D beside it, the view its Camera Follow 3D on the
/// camera: change their numbers in the editor.
/// </summary>
public sealed class Player : Component
{
    public float FallsBelow = -1.6f;
    public float SafeSeconds = 1.5f;

    [AssetType(AssetTypes.Audio)]
    public AssetRef JumpSound;

    [AssetType(AssetTypes.Audio)]
    public AssetRef HurtSound;

    private Vector3 _start;
    private float _safe;

    public override void Start()
    {
        _start = Transform.Position;
        GetComponent<Walker3D>()!.Jumped += () => Game.Current.PlaySound(JumpSound, 0.5f);
    }

    public override void Update()
    {
        _safe -= Time.DeltaTime;
        if (Transform.Position.Y < FallsBelow)
        {
            _safe = 0f;
            Hurt(Vector3.Zero);
            GetComponent<Walker3D>()!.Teleport(_start);
        }
    }

    /// <summary>A guard got the player: a heart less, and pushed away.</summary>
    public void Hurt(Vector3 push)
    {
        if (_safe > 0f || !Game.Current.IsPlaying)
        {
            return;
        }

        _safe = SafeSeconds;
        GetComponent<Walker3D>()!.Throw((push * 8f) + new Vector3(0f, 5f, 0f));
        CameraFollow3D.Shake(0.3f);
        Game.Current.PlaySound(HurtSound);
        Game.Current.LoseHeart();
    }
}
