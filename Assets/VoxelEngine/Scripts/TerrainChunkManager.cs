using Assets.Extensions;
using Assets.Resources;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

public partial class TerrainChunkManager : MonoBehaviour
{
    public static TerrainChunkManager instance;
    public ComputeVoxelMeshGenerator ComputeVoxelMeshGenerator;
    private static int fieldSize;
    private static int voxelDataRevision;
    public static int VoxelDataRevision => voxelDataRevision;
    internal bool IsCollapsing => isCollapsing;
    internal bool IsCubeCollapsed => isCubeCollapsed;
    internal void QueueCollapseVoxels(IReadOnlyList<VoxelModification> voxels)
    {
        if (isCollapsing) pendingCollapseVoxels.AddRange(voxels);
    }
    internal static void MarkVoxelDataChanged() => voxelDataRevision++;
    public static int MaxDepth;
    public Vector3Int HoleSize = new Vector3Int(2, 8, 2);
    public static int FieldSize => ChunkDataSize + 1;
    public TerrainChunk ChunkTemplate;
    public TerrainChunk Chunk;
    private const float DisconnectedVoxelCheckInterval = 1f;
    private const float CubeCollapseDuration = 3f;
    private const float CubeCollapseEndScale = 0.1f;
    private const float CubeCompressionDelaySeconds = 10f;
    private const float CubeCompressionGatherDuration = 0.8f;
    private const float CubeCompressionMergeDuration = 0.6f;
    private const float CubeCompressionStartScale = 0.1f;
    private const float CubeCompressionStartCubeletSize = 1f;
    private const float CubeCompressionAssemblyCubeletSize = 0.5f;
    private const float CubeCompressionFinalCubeletSize = 0.125f;
    private const float CubeCompressionGatherRadius = 1.1f;
    private const float CubeDecompressionScatterDuration = 0.55f;
    private const float CubeDecompressionDiscardDuration = 0.65f;
    private const float CubeDecompressionMergeDuration = 0.75f;
    private const float CubeDecompressionScatterMultiplier = 1.25f;
    private const int CubeDecompressionSurvivorIndex = 0;
    private const float CompressionAnnouncementFlashSpeed = 0.35f;
    private const float CompressionAnnouncementMessageInterval = 2f;
    private const float CompressionAnnouncementFadeSeconds = 5f;
    private const float CollapsedVoxelImpulseMultiplier = 32f;
    private const int CollapseDropBatchSize = 32;
    private const float CollapseDropSpawnAreaSize = 6f;
    private static readonly Color CompressionAnnouncementColorA = new(0.25f, 0.85f, 1f, 1f);
    private static readonly Color CompressionAnnouncementColorB = new(1f, 0.72f, 0.25f, 1f);
    [SerializeField] private AnimationCurve collapseShrinkCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
    [SerializeField] private TMP_Text compressionAnnouncement;
    private bool masteryPointGrantedForCubeClear;
    private bool isCollapsing;
    private bool isCubeCollapsed;
    public bool IsDecompressing { get; private set; }
    private Coroutine collapseRoutine;
    private Coroutine decompressionCompletionRoutine;
    private Vector3 chunkBasePosition;
    private Vector3 chunkBaseScale;
    private readonly List<VoxelModification> pendingCollapseVoxels = new();
    private readonly Dictionary<Vector3Int, float> pendingMiningDamage = new();
    private readonly List<GameObject> compressionCubelets = new();
    private float nextDisconnectedVoxelCheckTime;
    private int lastDisconnectedVoxelCheckRevision = -1;

    public static readonly float CubeSize = 0.5f;
    public static int ChunkWorldSize => Mathf.FloorToInt(CubeSize * ChunkDataSize);
    public static readonly int ChunkDataSize = 32;
    public static readonly int IsoLevel = 128;

    public static int NativeArraySize => (int)Mathf.Pow(FieldSize, 3) + 3;
    public static Vector3Int ChunkCenterOffset => ChunkOffset / 2;
    public static Vector3Int ChunkOffset => (int)ChunkWorldSize * Vector3Int.one;

    public void OnValidate()
    {
        fieldSize = ChunkDataSize + 1;
    }

    public void Awake()
    {
        instance = this;
        voxelDataRevision = 0;
        fieldSize = ChunkDataSize + 1;
        ChunkTemplate.Size = ChunkDataSize;
        chunkBasePosition = Chunk != null ? Chunk.transform.localPosition : ChunkTemplate.transform.localPosition;
        chunkBaseScale = Chunk != null ? Chunk.transform.localScale : ChunkTemplate.transform.localScale;
        compressionAnnouncement.gameObject.SetActive(false);
        MaxDepth = HoleSize.y * ChunkWorldSize;
    }

    private void Update()
    {
        if (isCollapsing || IsDecompressing || Time.time < nextDisconnectedVoxelCheckTime) return;
        nextDisconnectedVoxelCheckTime = Time.time + DisconnectedVoxelCheckInterval;
        if (lastDisconnectedVoxelCheckRevision == VoxelDataRevision) return;
        if (Chunk != null && Chunk.IsInitialized && !IsCenterVoxelSolid())
        {
            BeginCubeCollapse();
            return;
        }
        var disconnectedVoxels = DestroyDisconnectedVoxels();
        lastDisconnectedVoxelCheckRevision = VoxelDataRevision;
        if (disconnectedVoxels.Count >= 10)
        {
            var collapsePosition = Vector3.zero;
            foreach (var voxel in disconnectedVoxels) collapsePosition += voxel.Position;
            collapsePosition /= disconnectedVoxels.Count;
            SoundManager.instance.PlaySoundClipAtLocation(collapsePosition, "VoxelCollapse");
        }
        if (disconnectedVoxels.Count > 0) GameController.instance.SpawnDisconnectedResources(disconnectedVoxels);
        GrantCubeClearRewards();
    }

    #region Helpers
    public TerrainChunk GetChunkAtPosition(Vector3 worldPosition, bool CreateIfNotFound = false)
    {
        return GetChunkAtPosition(WorldPositionToChunkPosition(worldPosition), CreateIfNotFound);
    }

    public void GenerateMeshForChunk(TerrainChunk chunk, bool instant = false)
    {
        if (instant)
            ComputeVoxelMeshGenerator.GenerateChunkUpdate(chunk);
        else
            ComputeVoxelMeshGenerator.RequestMeshForChunk(chunk);
    }

    public void UpdateMeshForChunk(TerrainChunk chunk)
    {
        ComputeVoxelMeshGenerator.GenerateChunkUpdate(chunk);
    }

    public void RequestMeshForChunk(TerrainChunk chunk)
    {
       ComputeVoxelMeshGenerator.RequestMeshForChunk(chunk);
    }

    public TerrainChunk GetChunkAtPosition(Vector3Int chunkPosition, bool CreateIfNotFound = false)
    {
        if (Chunk != null) return Chunk.Offset == chunkPosition ? Chunk : null;
        return CreateIfNotFound ? CreateChunk(chunkPosition) : null;
    }

    public TerrainChunk CreateChunk(Vector3Int chunkPosition)
    {
        if (Chunk != null) return Chunk;
        ChunkTemplate.Offset = chunkPosition;
        Chunk = Instantiate(ChunkTemplate, ChunkWorldSize * (Vector3)chunkPosition, Quaternion.identity, transform);
        Chunk.name = Chunk.GetObjectName;
        chunkBasePosition = Chunk.transform.localPosition;
        chunkBaseScale = Chunk.transform.localScale;
        MarkVoxelDataChanged();
        return Chunk;
    }

    public static Vector3Int WorldPositionToChunkPosition(Vector3 position)
    {
        position /= ChunkWorldSize;
        return position.FloorToInt();
    }

    public Vector3Int WorldPositionToChunkPosition(Vector3Int position)
    {
        return new Vector3Int(Mathf.FloorToInt((float)position.x / ChunkWorldSize), Mathf.FloorToInt((float)position.y / ChunkWorldSize), Mathf.FloorToInt((float)position.z / ChunkWorldSize));
    }

    public static Vector3Int WorldPositionToLocalVoxelPosition(Vector3 position)
    {
        return (position / CubeSize - ChunkDataSize * WorldPositionToChunkPosition(position)).RoundToInt();
    }

    internal List<VoxelModification> DestroyDisconnectedVoxels()
    {
        if (Chunk == null || !Chunk.IsInitialized) return new List<VoxelModification>();
        var solidVoxels = new HashSet<Vector3Int>();
        var chunk = Chunk;
        for (var z = 0; z <= ChunkDataSize; z++)
            for (var y = 0; y <= ChunkDataSize; y++)
                for (var x = 0; x <= ChunkDataSize; x++)
                {
                    if (chunk.Density[GetIndex(x, y, z)] < IsoLevel) continue;
                    solidVoxels.Add(chunk.Offset * ChunkDataSize + new Vector3Int(x, y, z));
                }

        if (solidVoxels.Count == 0) return new List<VoxelModification>();
        var center = new Vector3Int(Mathf.RoundToInt(GameController.CubeOffset.x / CubeSize), Mathf.RoundToInt(GameController.CubeOffset.y / CubeSize), Mathf.RoundToInt(GameController.CubeOffset.z / CubeSize));
        var connectedVoxels = new HashSet<Vector3Int>();
        var pendingVoxels = new Queue<Vector3Int>();
        if (solidVoxels.Contains(center))
        {
            connectedVoxels.Add(center);
            pendingVoxels.Enqueue(center);
        }
        while (pendingVoxels.Count > 0)
        {
            var voxel = pendingVoxels.Dequeue();
            AddConnectedVoxel(voxel + Vector3Int.right, solidVoxels, connectedVoxels, pendingVoxels);
            AddConnectedVoxel(voxel + Vector3Int.left, solidVoxels, connectedVoxels, pendingVoxels);
            AddConnectedVoxel(voxel + Vector3Int.up, solidVoxels, connectedVoxels, pendingVoxels);
            AddConnectedVoxel(voxel + Vector3Int.down, solidVoxels, connectedVoxels, pendingVoxels);
            AddConnectedVoxel(voxel + new Vector3Int(0, 0, 1), solidVoxels, connectedVoxels, pendingVoxels);
            AddConnectedVoxel(voxel + new Vector3Int(0, 0, -1), solidVoxels, connectedVoxels, pendingVoxels);
        }

        if (connectedVoxels.Count == solidVoxels.Count) return new List<VoxelModification>();
        var disconnectedVoxels = new HashSet<Vector3Int>(solidVoxels);
        disconnectedVoxels.ExceptWith(connectedVoxels);
        var removedResources = new List<VoxelModification>(disconnectedVoxels.Count);
        var changed = false;
        for (var z = 0; z <= ChunkDataSize; z++)
            for (var y = 0; y <= ChunkDataSize; y++)
                for (var x = 0; x <= ChunkDataSize; x++)
                {
                    var index = GetIndex(x, y, z);
                    var voxel = chunk.Offset * ChunkDataSize + new Vector3Int(x, y, z);
                    var density = chunk.Density[index];
                    if (density < IsoLevel || !disconnectedVoxels.Contains(voxel)) continue;
                    removedResources.Add(new VoxelModification { IsoFlip = true, Density = 0, Material = chunk.Material[index], Position = (Vector3)voxel * CubeSize });
                    chunk.Density[index] = 0;
                    changed = true;
                }
        if (changed)
        {
            MarkVoxelDataChanged();
            chunk.MakeDirty();
        }
        return removedResources;
    }

    private static void AddConnectedVoxel(Vector3Int voxel, HashSet<Vector3Int> solidVoxels, HashSet<Vector3Int> connectedVoxels, Queue<Vector3Int> pendingVoxels)
    {
        if (solidVoxels.Contains(voxel) && connectedVoxels.Add(voxel)) pendingVoxels.Enqueue(voxel);
    }



    private static Vector3Int CenterVoxelPosition => new Vector3Int(Mathf.RoundToInt(GameController.CubeOffset.x / CubeSize), Mathf.RoundToInt(GameController.CubeOffset.y / CubeSize), Mathf.RoundToInt(GameController.CubeOffset.z / CubeSize));

    private bool IsCenterVoxelSolid()
    {
        var localCenter = CenterVoxelPosition - Chunk.Offset * ChunkDataSize;
        if (localCenter.x < 0 || localCenter.x > ChunkDataSize || localCenter.y < 0 || localCenter.y > ChunkDataSize || localCenter.z < 0 || localCenter.z > ChunkDataSize) return false;
        return Chunk.Density[GetIndex(localCenter.x, localCenter.y, localCenter.z)] >= IsoLevel;
    }

    private void BeginCubeCollapse()
    {
        if (isCollapsing) return;
        isCollapsing = true;
        collapseRoutine = StartCoroutine(CollapseCube());
    }

    private IEnumerator CollapseCube()
    {
        SoundManager.instance.PlaySoundClipAtLocation(Chunk.transform.position, "CubeCollapse");
        var startingPosition = Chunk.transform.localPosition;
        var startingScale = Chunk.transform.localScale;
        var originalCollapseCenter = Chunk.transform.TransformPoint((Vector3)ChunkCenterOffset);
        var centerOffset = Vector3.Scale((Vector3)ChunkCenterOffset, startingScale);
        var elapsed = 0f;
        while (elapsed < CubeCollapseDuration)
        {
            elapsed += Time.deltaTime;
            var progress = Mathf.Clamp01(elapsed / CubeCollapseDuration);
            var curveProgress = collapseShrinkCurve.Evaluate(progress);
            var scaleMultiplier = Mathf.Lerp(1f, CubeCollapseEndScale, curveProgress);
            Chunk.transform.localScale = startingScale * scaleMultiplier;
            Chunk.transform.localPosition = startingPosition + Chunk.transform.localRotation * centerOffset * (1f - scaleMultiplier);
            yield return null;
        }
        Chunk.transform.localScale = startingScale * CubeCollapseEndScale;
        Chunk.transform.localPosition = startingPosition + Chunk.transform.localRotation * centerOffset * (1f - CubeCollapseEndScale);
        var releasedVoxels = new List<VoxelModification>(pendingCollapseVoxels);
        pendingCollapseVoxels.Clear();
        var collapsedCenter = Chunk.transform.TransformPoint((Vector3)ChunkCenterOffset);
        for (var index = 0; index < releasedVoxels.Count; index++) releasedVoxels[index] = ScaleCollapseVoxelPosition(releasedVoxels[index], originalCollapseCenter, collapsedCenter);
        var changed = false;
        for (var z = 0; z <= ChunkDataSize; z++)
            for (var y = 0; y <= ChunkDataSize; y++)
                for (var x = 0; x <= ChunkDataSize; x++)
                {
                    var index = GetIndex(x, y, z);
                    var density = Chunk.Density[index];
                    var voxel = Chunk.Offset * ChunkDataSize + new Vector3Int(x, y, z);
                    if (density >= IsoLevel) releasedVoxels.Add(new VoxelModification { IsoFlip = true, Density = 0, Material = Chunk.Material[index], Position = Chunk.transform.TransformPoint((Vector3)(voxel - Chunk.Offset * ChunkDataSize) * CubeSize) });
                    if (density == 0) continue;
                    Chunk.Density[index] = 0;
                    changed = true;
                }
        if (changed)
        {
            MarkVoxelDataChanged();
            Chunk.MakeDirty();
        }
        isCubeCollapsed = true;
        if (releasedVoxels.Count >= 10)
        {
            var collapsePosition = Vector3.zero;
            foreach (var voxel in releasedVoxels) collapsePosition += voxel.Position;
            SoundManager.instance.PlaySoundClipAtLocation(collapsePosition / releasedVoxels.Count, "VoxelCollapse");
        }
        if (releasedVoxels.Count > 0) yield return SpawnCollapseDropsInBatches(releasedVoxels, collapsedCenter);
        lastDisconnectedVoxelCheckRevision = VoxelDataRevision;
        GrantCubeClearRewards();
        yield return ShowCompressionCountdown();
        pendingMiningDamage.Clear();
        var resourceValueIncreased = GameController.instance.CompressCube();
        compressionAnnouncement.text = "Cube compressing";
        compressionAnnouncement.color = Color.white;
        yield return CompressAndRespawnCube(collapsedCenter);
        yield return ShowCompressionComplete(resourceValueIncreased);
        collapseRoutine = null;
        isCollapsing = false;
    }

    private IEnumerator ShowCompressionCountdown()
    {
        compressionAnnouncement.gameObject.SetActive(true);
        var remainingSeconds = CubeCompressionDelaySeconds;
        while (remainingSeconds > 0f)
        {
            compressionAnnouncement.text = $"Compression starting in: {remainingSeconds:00.00}s";
            compressionAnnouncement.color = Color.Lerp(CompressionAnnouncementColorA, CompressionAnnouncementColorB, Mathf.PingPong(Time.time * CompressionAnnouncementFlashSpeed, 1f));
            remainingSeconds = Mathf.Max(0f, remainingSeconds - Time.deltaTime);
            yield return null;
        }
    }

    private IEnumerator CompressAndRespawnCube(Vector3 compressionCenter)
    {
        var cubelets = new GameObject[8];
        var fullCubeletSize = ChunkWorldSize * CubeCompressionStartCubeletSize;
        var assemblyCubeletSize = ChunkWorldSize * CubeCompressionAssemblyCubeletSize;
        var finalCubeletSize = ChunkWorldSize * CubeCompressionFinalCubeletSize;
        var gatherRadius = ChunkWorldSize * CubeCompressionGatherRadius;
        var cubeMaterial = Chunk.GetComponent<MeshRenderer>().sharedMaterial;
        for (var index = 0; index < cubelets.Length; index++)
        {
            var cubelet = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(cubelet.GetComponent<BoxCollider>());
            cubelet.GetComponent<MeshRenderer>().sharedMaterial = cubeMaterial;
            cubelet.transform.localScale = Vector3.one * fullCubeletSize;
            cubelet.transform.position = compressionCenter + GetCompressionCubeletDirection(index) * gatherRadius;
            cubelets[index] = cubelet;
            compressionCubelets.Add(cubelet);
        }
        var elapsed = 0f;
        while (elapsed < CubeCompressionGatherDuration)
        {
            elapsed += Time.deltaTime;
            var progress = collapseShrinkCurve.Evaluate(Mathf.Clamp01(elapsed / CubeCompressionGatherDuration));
            for (var index = 0; index < cubelets.Length; index++)
            {
                var direction = GetCompressionCubeletDirection(index);
                var assemblyPosition = compressionCenter + direction * (assemblyCubeletSize * 0.5f);
                cubelets[index].transform.position = Vector3.Lerp(compressionCenter + direction * gatherRadius, assemblyPosition, progress);
                cubelets[index].transform.localScale = Vector3.one * Mathf.Lerp(fullCubeletSize, assemblyCubeletSize, progress);
            }
            yield return null;
        }
        SetChunkCompressionScale(CubeCompressionStartScale);
        Chunk.LoadChunkData(Chunk.ChunkData.Density, Chunk.ChunkData.Material);
        elapsed = 0f;
        while (elapsed < CubeCompressionMergeDuration)
        {
            elapsed += Time.deltaTime;
            var progress = collapseShrinkCurve.Evaluate(Mathf.Clamp01(elapsed / CubeCompressionMergeDuration));
            SetChunkCompressionScale(Mathf.Lerp(CubeCompressionStartScale, 1f, progress));
            for (var index = 0; index < cubelets.Length; index++)
            {
                var direction = GetCompressionCubeletDirection(index);
                var assemblyPosition = compressionCenter + direction * (assemblyCubeletSize * 0.5f);
                cubelets[index].transform.position = Vector3.Lerp(assemblyPosition, compressionCenter, progress);
                cubelets[index].transform.localScale = Vector3.one * Mathf.Lerp(assemblyCubeletSize, finalCubeletSize, progress);
            }
            yield return null;
        }
        SetChunkCompressionScale(1f);
        for (var index = 0; index < cubelets.Length; index++) Destroy(cubelets[index]);
        compressionCubelets.Clear();
        pendingMiningDamage.Clear();
        isCubeCollapsed = false;
        masteryPointGrantedForCubeClear = false;
        lastDisconnectedVoxelCheckRevision = VoxelDataRevision;
        nextDisconnectedVoxelCheckTime = Time.time + DisconnectedVoxelCheckInterval;
    }

    private IEnumerator ShowCompressionComplete(bool resourceValueIncreased)
    {
        yield return ShowCompletionMessages(new[] { "Cube Compressed...", resourceValueIncreased ? "Resource value increased" : "Maximum resource value reached", "Cube density increased." });
    }

    private IEnumerator ShowDecompressionComplete()
    {
        yield return ShowCompletionMessages(new[] { "Cube Decompressed", "Resource Value Decreased", "Cube Density Decreased." });
        decompressionCompletionRoutine = null;
    }

    private IEnumerator ShowCompletionMessages(string[] messages)
    {
        compressionAnnouncement.gameObject.SetActive(true);
        compressionAnnouncement.text = messages[0];
        var elapsed = 0f;
        compressionAnnouncement.color = GetCompressionAnnouncementColor(elapsed, 1f);
        for (var index = 1; index < messages.Length; index++)
        {
            var intervalElapsed = 0f;
            while (intervalElapsed < CompressionAnnouncementMessageInterval)
            {
                var deltaTime = Time.deltaTime;
                intervalElapsed += deltaTime;
                elapsed += deltaTime;
                compressionAnnouncement.color = GetCompressionAnnouncementColor(elapsed, 1f);
                yield return null;
            }
            compressionAnnouncement.text += $"\n{messages[index]}";
        }
        var fadeElapsed = 0f;
        while (fadeElapsed < CompressionAnnouncementFadeSeconds)
        {
            var deltaTime = Time.deltaTime;
            fadeElapsed += deltaTime;
            elapsed += deltaTime;
            compressionAnnouncement.color = GetCompressionAnnouncementColor(elapsed, 1f - Mathf.Clamp01(fadeElapsed / CompressionAnnouncementFadeSeconds));
            yield return null;
        }
        compressionAnnouncement.gameObject.SetActive(false);
    }

    private static Color GetCompressionAnnouncementColor(float elapsed, float alpha)
    {
        var color = Color.Lerp(CompressionAnnouncementColorA, CompressionAnnouncementColorB, Mathf.PingPong(elapsed * CompressionAnnouncementFlashSpeed, 1f));
        color.a = alpha;
        return color;
    }

    private static Vector3 GetCompressionCubeletDirection(int index)
    {
        return new Vector3((index & 1) == 0 ? -1f : 1f, (index & 2) == 0 ? -1f : 1f, (index & 4) == 0 ? -1f : 1f);
    }

    private void SetChunkCompressionScale(float scale)
    {
        Chunk.transform.localScale = chunkBaseScale * scale;
        var centerOffset = Vector3.Scale((Vector3)ChunkCenterOffset, chunkBaseScale);
        Chunk.transform.localPosition = chunkBasePosition + Chunk.transform.localRotation * centerOffset * (1f - scale);
    }

    private static VoxelModification ScaleCollapseVoxelPosition(VoxelModification voxel, Vector3 originalCenter, Vector3 collapsedCenter)
    {
        voxel.Position = collapsedCenter + (voxel.Position - originalCenter) * CubeCollapseEndScale;
        return voxel;
    }

    private IEnumerator SpawnCollapseDropsInBatches(List<VoxelModification> releasedVoxels, Vector3 spawnAreaCenter)
    {
        var halfAreaSize = CollapseDropSpawnAreaSize * 0.5f;
        var sourceIndex = 0;
        while (sourceIndex < releasedVoxels.Count)
        {
            var spawnedCount = 0;
            while (sourceIndex < releasedVoxels.Count && spawnedCount < CollapseDropBatchSize)
            {
                var remainingDrops = releasedVoxels.Count - sourceIndex;
                var maximumTier = 0;
                while (maximumTier < 5 && (1 << (maximumTier + 1)) <= remainingDrops) maximumTier++;
                var tier = UnityEngine.Random.Range(0, maximumTier + 1);
                var consumedDrops = 1 << tier;
                var voxel = releasedVoxels[sourceIndex];
                voxel.Position = spawnAreaCenter + new Vector3(UnityEngine.Random.Range(-halfAreaSize, halfAreaSize), UnityEngine.Random.Range(-halfAreaSize, halfAreaSize), UnityEngine.Random.Range(-halfAreaSize, halfAreaSize));
                GameController.instance.SpawnCollapseResource(voxel, UnityEngine.Random.onUnitSphere, CollapsedVoxelImpulseMultiplier, tier);
                sourceIndex += consumedDrops;
                spawnedCount++;
            }
            if (sourceIndex < releasedVoxels.Count) yield return null;
        }
    }

    /// <summary>Plays the decompression animation while restoring the terrain at its current level.</summary>
    public void DecompressCube()
    {
        if (IsDecompressing) return;
        if (decompressionCompletionRoutine != null)
        {
            StopCoroutine(decompressionCompletionRoutine);
            decompressionCompletionRoutine = null;
        }
        if (collapseRoutine != null) StopCoroutine(collapseRoutine);
        collapseRoutine = null;
        StartCoroutine(DecompressCubeAnimation());
    }

    private IEnumerator DecompressCubeAnimation()
    {
        IsDecompressing = true;
        isCollapsing = false;
        isCubeCollapsed = false;
        pendingCollapseVoxels.Clear();
        pendingMiningDamage.Clear();
        compressionAnnouncement.gameObject.SetActive(false);
        masteryPointGrantedForCubeClear = false;
        for (var index = 0; index < compressionCubelets.Count; index++) Destroy(compressionCubelets[index]);
        compressionCubelets.Clear();
        var chunkRenderer = Chunk.GetComponent<MeshRenderer>();
        var chunkCollider = Chunk.GetComponent<MeshCollider>();
        var decompressionCenter = Chunk.transform.TransformPoint((Vector3)ChunkCenterOffset);
        chunkRenderer.enabled = false;
        chunkCollider.enabled = false;
        Chunk.transform.localPosition = chunkBasePosition;
        Chunk.transform.localScale = chunkBaseScale;
        Chunk.LoadChunkData(Chunk.ChunkData.Density, Chunk.ChunkData.Material);
        SetChunkCompressionScale(CubeCompressionStartScale);
        var cubeMaterial = chunkRenderer.sharedMaterial;
        var cubeletScale = Vector3.Scale(chunkBaseScale, Vector3.one * (ChunkWorldSize * 0.5f));
        var cubeletOffset = cubeletScale * 0.5f;
        var cubelets = new GameObject[8];
        var initialPositions = new Vector3[8];
        var scatteredPositions = new Vector3[8];
        for (var index = 0; index < cubelets.Length; index++)
        {
            var direction = GetCompressionCubeletDirection(index);
            initialPositions[index] = decompressionCenter + Vector3.Scale(direction, cubeletOffset);
            scatteredPositions[index] = decompressionCenter + Vector3.Scale(direction, cubeletOffset * CubeDecompressionScatterMultiplier);
            var cubelet = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(cubelet.GetComponent<BoxCollider>());
            cubelet.GetComponent<MeshRenderer>().sharedMaterial = cubeMaterial;
            cubelet.transform.rotation = Chunk.transform.rotation;
            cubelet.transform.localScale = cubeletScale;
            cubelet.transform.position = initialPositions[index];
            cubelets[index] = cubelet;
            compressionCubelets.Add(cubelet);
        }
        var elapsed = 0f;
        while (elapsed < CubeDecompressionScatterDuration)
        {
            elapsed += Time.deltaTime;
            var progress = collapseShrinkCurve.Evaluate(Mathf.Clamp01(elapsed / CubeDecompressionScatterDuration));
            for (var index = 0; index < cubelets.Length; index++) cubelets[index].transform.position = Vector3.Lerp(initialPositions[index], scatteredPositions[index], progress);
            yield return null;
        }
        chunkRenderer.enabled = true;
        elapsed = 0f;
        while (elapsed < CubeDecompressionDiscardDuration)
        {
            elapsed += Time.deltaTime;
            var progress = collapseShrinkCurve.Evaluate(Mathf.Clamp01(elapsed / CubeDecompressionDiscardDuration));
            for (var index = 0; index < cubelets.Length; index++)
            {
                var cubelet = cubelets[index];
                var direction = GetCompressionCubeletDirection(index);
                if (index == CubeDecompressionSurvivorIndex)
                {
                    cubelet.transform.position = Vector3.Lerp(scatteredPositions[index], decompressionCenter, progress);
                    cubelet.transform.localScale = Vector3.Lerp(cubeletScale, Vector3.Scale(chunkBaseScale, Vector3.one * ChunkWorldSize), progress);
                }
                else
                {
                    var discardedPosition = scatteredPositions[index] + Vector3.Scale(direction, cubeletOffset * 0.75f);
                    cubelet.transform.position = Vector3.Lerp(scatteredPositions[index], discardedPosition, progress);
                    cubelet.transform.localScale = Vector3.Lerp(cubeletScale, Vector3.zero, progress);
                }
            }
            SetChunkCompressionScale(Mathf.Lerp(CubeCompressionStartScale, 1f, progress));
            yield return null;
        }
        for (var index = 0; index < cubelets.Length; index++) Destroy(cubelets[index]);
        compressionCubelets.Clear();
        SetChunkCompressionScale(1f);
        chunkRenderer.enabled = true;
        chunkCollider.enabled = true;
        isCubeCollapsed = false;
        pendingMiningDamage.Clear();
        lastDisconnectedVoxelCheckRevision = VoxelDataRevision;
        nextDisconnectedVoxelCheckTime = Time.time + DisconnectedVoxelCheckInterval;
        IsDecompressing = false;
        UIController.Instance.RefreshCompressionControls();
        decompressionCompletionRoutine = StartCoroutine(ShowDecompressionComplete());
    }


    bool IsCubeCleared()
    {
        if (Chunk == null || !Chunk.IsInitialized) return false;
        for (var index = 0; index < Chunk.Density.Length; index++)
            if (Chunk.Density[index] >= IsoLevel) return false;
        return true;
    }

    private void GrantCubeClearRewards()
    {
        if (!IsCubeCleared()) return;
        if (!masteryPointGrantedForCubeClear)
        {
            masteryPointGrantedForCubeClear = true;
            MasterySystem.Instance.AddSkillPoints(1);
        }
    }

    public VoxelModification MineChunksAtPosition(Vector3 worldPoint, float amount, Vector3 normal)
    {
        return VoxelModification(worldPoint, amount, normal);
    }

    private VoxelModification VoxelModification(Vector3 worldPoint, float amount, Vector3 normal)
    {
        if (isCollapsing) return new VoxelModification();
        var chunkPosition = WorldPositionToChunkPosition(worldPoint);
        var chunk = GetChunkAtPosition(chunkPosition);
        if (chunk == null || amount <= 0f) return new VoxelModification();
        var voxelLocalPosition = (worldPoint / CubeSize - ChunkDataSize * chunkPosition).FloorToInt();
        var voxelPosition = chunk.Offset * ChunkDataSize + voxelLocalPosition;
        var voxelMaterial = (VoxelMaterial)chunk.GetMaterial(voxelLocalPosition);
        var adjustedDamage = amount / (GameController.instance.CubeHardnessMultiplier * voxelMaterial.GetMaterialHardness());
        if (pendingMiningDamage.TryGetValue(voxelPosition, out var remainingDamage)) adjustedDamage += remainingDamage;
        var materialAdjustedDensity = Mathf.FloorToInt(adjustedDamage);
        pendingMiningDamage[voxelPosition] = adjustedDamage - materialAdjustedDensity;
        if (materialAdjustedDensity <= 0) return new VoxelModification();
        var modification = chunk.AdjustDensity(voxelLocalPosition, -materialAdjustedDensity);
        if (modification.Density < IsoLevel) pendingMiningDamage.Remove(voxelPosition);
        modification.Position = (Vector3)voxelPosition * CubeSize;
        chunk.MakeDirty();
        if (modification.IsoFlip && modification.Density < IsoLevel && voxelPosition == CenterVoxelPosition)
        {
            pendingCollapseVoxels.Add(new VoxelModification { IsoFlip = true, Density = 0, Material = modification.Material, Position = modification.Position });
            modification.IsoFlip = false;
            BeginCubeCollapse();
        }
        return modification;
    }

    public void VoxelMaterialModification(Vector3 worldPoint, VoxelMaterial material)
    {
        if (isCollapsing) return;
        var chunkPosition = WorldPositionToChunkPosition(worldPoint);
        var chunk = GetChunkAtPosition(chunkPosition);
        if (chunk == null) return;
        var voxelLocalPosition = (worldPoint / CubeSize - ChunkDataSize * chunkPosition).FloorToInt();
        chunk.SetMaterial(voxelLocalPosition, (int)material);
        chunk.MakeDirty();
    }

    #endregion

    public static int GetIndex(int x, int y, int z)
    {
        return x + y * fieldSize + z * fieldSize * fieldSize;
    }

    internal float GetVoxelDensityAtPosition(Vector3 worldPosition)
    {
        var chunk = GetChunkAtPosition(worldPosition);
        var localVoxelPosition = WorldPositionToLocalVoxelPosition(worldPosition);
        var density = chunk != null ? chunk.GetDensity(localVoxelPosition) : -1;
        return density;
    }

    internal float GetVoxelMaterialAtPosition(Vector3 worldPosition)
    {
        var chunk = GetChunkAtPosition(worldPosition);
        var localVoxelPosition = WorldPositionToLocalVoxelPosition(worldPosition);
        var material = chunk != null ? chunk.GetMaterial(localVoxelPosition) : 0;
        return material;
    }

    public bool VoxelIsDense(Vector3 worldPosition)
    {
        return GetVoxelDensityAtPosition(worldPosition) >= IsoLevel;
    }

    public bool IsEntityOutOfbounds(Vector3 worldPosition)
    {
        return IsUnderGround(worldPosition) && worldPosition.y > -MaxDepth;
    }

    public bool IsUnderGround(Vector3 worldPosition)
    {
        if (IsInsideHoleArea(worldPosition))
            return VoxelIsDense(worldPosition);
        return 0 > worldPosition.y;
    }

    public bool IsInsideHoleArea(Vector3 worldPosition) => 0 <= worldPosition.x && worldPosition.x <= ChunkWorldSize * 2f && 0 <= worldPosition.z && worldPosition.z <= ChunkWorldSize * 2f;
    
}