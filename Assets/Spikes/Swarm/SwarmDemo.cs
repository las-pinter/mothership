// SPIKE (M1): throwaway demo that drives Mothership.Sim.Swarm and draws it. Not production code.
using System.Diagnostics;
using Mothership.Sim;
using UnityEngine;
using Vector3 = UnityEngine.Vector3;

public class SwarmDemo : MonoBehaviour
{
    private const int BatchSize = 1023;

    [SerializeField] private Mesh shipMesh;
    [SerializeField] private Material shipMaterial;
    [SerializeField] private int shipCount = 2000;
    [SerializeField] private int seed = 1;

    private Swarm _swarm;
    private float _accumulator;
    private Matrix4x4[] _matrices;
    private RenderParams _renderParams;
    private float _smoothedDelta = 1f / 60f;
    private double _lastStepMs;

    public long Tick => _swarm?.Tick ?? 0;

    private void Start()
    {
        _swarm = new Swarm(new SwarmConfig { ShipCount = shipCount, Seed = (ulong)seed });
        _matrices = new Matrix4x4[_swarm.Count];
        if (shipMesh == null)
        {
            shipMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        }

        _renderParams = new RenderParams(shipMaterial);
    }

    private void Update()
    {
        var step = 1f / 30f;
        _accumulator += Time.deltaTime;
        var steps = 0;
        while (_accumulator >= step && steps < 5)
        {
            var watch = Stopwatch.StartNew();
            _swarm.Step();
            _lastStepMs = watch.Elapsed.TotalMilliseconds;
            _accumulator -= step;
            steps++;
        }

        if (steps == 5)
        {
            _accumulator = 0f; // too far behind: drop time rather than spiral
        }

        Draw(_accumulator / step);
        _smoothedDelta = Mathf.Lerp(_smoothedDelta, Time.unscaledDeltaTime, 0.05f);
    }

    private void Draw(float alpha)
    {
        var current = _swarm.Positions;
        var previous = _swarm.PreviousPositions;
        for (var i = 0; i < _swarm.Count; i++)
        {
            var from = ToUnity(previous[i]);
            var to = ToUnity(current[i]);
            var position = Vector3.LerpUnclamped(from, to, alpha);
            var direction = to - from;
            var rotation = direction.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(direction) : Quaternion.identity;
            var size = _swarm.Sizes[i];
            _matrices[i] = Matrix4x4.TRS(position, rotation, new Vector3(size * 0.4f, size * 0.25f, size));
        }

        if (_renderParams.material == null)
        {
            return;
        }

        for (var start = 0; start < _matrices.Length; start += BatchSize)
        {
            var count = Mathf.Min(BatchSize, _matrices.Length - start);
            Graphics.RenderMeshInstanced(_renderParams, shipMesh, 0, _matrices, count, start);
        }
    }

    private static Vector3 ToUnity(System.Numerics.Vector3 v) => new Vector3(v.X, v.Y, v.Z);

    private void OnGUI()
    {
        var fps = 1f / Mathf.Max(_smoothedDelta, 1e-4f);
        GUI.Label(new Rect(10, 10, 400, 60),
            $"FPS {fps:F0}   ships {_swarm?.Count ?? 0}\nsim step {_lastStepMs:F2} ms   tick {Tick}\nright-drag: orbit   wheel: zoom");
    }
}
