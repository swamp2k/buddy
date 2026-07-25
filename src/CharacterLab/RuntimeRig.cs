using DesktopBuddy.CharacterPackages;
using Godot;

namespace DesktopBuddy.CharacterLab;

public enum RigTransformLayer
{
    Attention,
    Expression,
    DirectPose,
    Behaviour,
    MicroMotion,
    SecondaryMotion,
    EyeAnimation
}

public readonly record struct RigLayerTransform(Vector2 Position, float RotationDegrees, Vector2 Scale)
{
    public static RigLayerTransform Identity => new(Vector2.Zero, 0, Vector2.One);
}

public readonly record struct RigBaseTransform(
    Vector2 Position,
    float RotationDegrees,
    Vector2 Scale,
    float Opacity);

/// <summary>
/// Package-driven runtime access to a loaded rig. This class deliberately knows
/// only generic node ids, hierarchy, local transforms, and semantic mappings.
/// </summary>
public sealed partial class RuntimeRig : Node2D
{
    private readonly LoadedCharacterPackage _package;
    private readonly Dictionary<string, Node2D> _nodes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, RigBaseTransform> _baseTransforms = new(StringComparer.Ordinal);
    private readonly Dictionary<(string NodeId, RigTransformLayer Layer), RigLayerTransform> _layers = new();
    private string? _selectedNodeId;

    public RuntimeRig(LoadedCharacterPackage package)
    {
        _package = package;
        Name = $"Rig_{package.Manifest.Id}";
        BuildHierarchy();
    }

    public event Action<string?>? SelectionChanged;

    public event Action<string?>? ResetPerformed;

    public LoadedCharacterPackage Package => _package;

    public IReadOnlyDictionary<string, Node2D> Nodes => _nodes;

    public string? SelectedNodeId => _selectedNodeId;

    public Node2D? SelectedNode =>
        _selectedNodeId is not null && _nodes.TryGetValue(_selectedNodeId, out var node) ? node : null;

    public bool TryGetNode(string nodeId, out Node2D node) => _nodes.TryGetValue(nodeId, out node!);

    public bool TryGetSemanticGlobalPosition(string role, out Vector2 position)
    {
        position = Vector2.Zero;
        if (!_package.Manifest.SemanticRoles.TryGetValue(role, out var nodeId) ||
            !_nodes.TryGetValue(nodeId, out var node))
        {
            return false;
        }

        position = node.GlobalPosition;
        return true;
    }

    public bool TryGetBaseTransform(string nodeId, out RigBaseTransform transform) =>
        _baseTransforms.TryGetValue(nodeId, out transform);

    public RigLayerTransform GetLayerTransform(string nodeId, RigTransformLayer layer) =>
        _layers.TryGetValue((nodeId, layer), out var transform) ? transform : RigLayerTransform.Identity;

    public bool SetLayerTransform(string nodeId, RigTransformLayer layer, RigLayerTransform transform)
    {
        if (!_nodes.ContainsKey(nodeId))
        {
            return false;
        }

        _layers[(nodeId, layer)] = transform;
        Recompose(nodeId);
        return true;
    }

    public bool ClearLayer(string nodeId, RigTransformLayer layer)
    {
        if (!_nodes.ContainsKey(nodeId))
        {
            return false;
        }

        _layers.Remove((nodeId, layer));
        Recompose(nodeId);
        return true;
    }

    public bool TrySelectNode(string? nodeId)
    {
        if (nodeId is null || !_nodes.ContainsKey(nodeId))
        {
            return false;
        }

        if (_selectedNodeId == nodeId)
        {
            return true;
        }

        _selectedNodeId = nodeId;
        SelectionChanged?.Invoke(nodeId);
        return true;
    }

    public bool TrySelectAt(Vector2 canvasPosition)
    {
        for (var index = _package.Rig.Nodes.Count - 1; index >= 0; index--)
        {
            var definition = _package.Rig.Nodes[index];
            var visual = GetVisual(_nodes[definition.Id]);
            if (visual is null || !visual.IsVisibleInTree())
            {
                continue;
            }

            var localPoint = visual.GetGlobalTransformWithCanvas().AffineInverse() * canvasPosition;
            if (visual.GetRect().HasPoint(localPoint))
            {
                return TrySelectNode(definition.Id);
            }
        }

        return false;
    }

    public bool ApplyLocalTransform(
        string nodeId,
        float x,
        float y,
        float rotationDegrees,
        float scaleX,
        float scaleY,
        float opacity)
    {
        if (!_nodes.TryGetValue(nodeId, out var node))
        {
            return false;
        }

        _baseTransforms[nodeId] = new RigBaseTransform(
            new Vector2(x, y),
            rotationDegrees,
            new Vector2(scaleX, scaleY),
            Mathf.Clamp(opacity, 0, 1));
        Recompose(nodeId);
        return true;
    }

    public bool ResetNode(string nodeId)
    {
        if (!_nodes.TryGetValue(nodeId, out var node))
        {
            return false;
        }

        var definition = _package.Rig.Nodes.First(item => item.Id == nodeId);
        _baseTransforms[nodeId] = BaseFromDefinition(definition);
        foreach (var layer in Enum.GetValues<RigTransformLayer>())
        {
            _layers.Remove((nodeId, layer));
        }

        Recompose(nodeId);
        ResetPerformed?.Invoke(nodeId);
        return true;
    }

    public void ResetAll()
    {
        _layers.Clear();
        foreach (var definition in _package.Rig.Nodes)
        {
            _baseTransforms[definition.Id] = BaseFromDefinition(definition);
            Recompose(definition.Id);
        }

        ResetPerformed?.Invoke(null);
    }

    public static Sprite2D? GetVisual(Node2D node) => node.GetNodeOrNull<Sprite2D>("Visual");

    private void BuildHierarchy()
    {
        foreach (var definition in _package.Rig.Nodes)
        {
            var part = CreatePart(_package.PackageDirectory, definition);
            _nodes.Add(definition.Id, part);
            _baseTransforms.Add(definition.Id, BaseFromDefinition(definition));

            if (definition.Parent is null)
            {
                AddChild(part);
            }
            else
            {
                _nodes[definition.Parent].AddChild(part);
            }
        }
    }

    private static Node2D CreatePart(string packageDirectory, RigNodeDefinition definition)
    {
        var part = new Node2D { Name = definition.Id, ZIndex = definition.ZIndex };
        ApplyDefinition(part, definition);

        if (definition.Asset is null)
        {
            return part;
        }

        var assetPath = CharacterPackageLoader.CombineResourcePath(packageDirectory, definition.Asset);
        var texture = ResourceLoader.Load<Texture2D>(assetPath)
            ?? throw new InvalidDataException($"Rig asset could not be loaded: {assetPath}");

        part.AddChild(new Sprite2D
        {
            Name = "Visual",
            Texture = texture,
            Centered = true,
            Position = new Vector2(-definition.Anchor.X, -definition.Anchor.Y)
        });

        return part;
    }

    private static void ApplyDefinition(Node2D node, RigNodeDefinition definition)
    {
        var transform = definition.Transform;
        node.Position = new Vector2(transform.X, transform.Y);
        node.RotationDegrees = transform.Rotation;
        node.Scale = new Vector2(transform.ScaleX, transform.ScaleY);
        node.Modulate = new Color(1, 1, 1, Mathf.Clamp(transform.Opacity, 0, 1));
        node.ZIndex = definition.ZIndex;
    }

    private static RigBaseTransform BaseFromDefinition(RigNodeDefinition definition)
    {
        var transform = definition.Transform;
        return new RigBaseTransform(
            new Vector2(transform.X, transform.Y),
            transform.Rotation,
            new Vector2(transform.ScaleX, transform.ScaleY),
            Mathf.Clamp(transform.Opacity, 0, 1));
    }

    private void Recompose(string nodeId)
    {
        var node = _nodes[nodeId];
        var baseTransform = _baseTransforms[nodeId];
        var position = baseTransform.Position;
        var rotation = baseTransform.RotationDegrees;
        var scale = baseTransform.Scale;

        foreach (var layer in Enum.GetValues<RigTransformLayer>())
        {
            var offset = GetLayerTransform(nodeId, layer);
            position += offset.Position;
            rotation += offset.RotationDegrees;
            scale *= offset.Scale;
        }

        node.Position = position;
        node.RotationDegrees = rotation;
        node.Scale = scale;
        node.Modulate = new Color(node.Modulate.R, node.Modulate.G, node.Modulate.B, baseTransform.Opacity);
    }
}
