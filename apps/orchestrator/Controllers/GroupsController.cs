using Microsoft.AspNetCore.Mvc;
using AudioOrchestrator.Services;
using AudioOrchestrator.Data;
using Microsoft.EntityFrameworkCore;
using AudioOrchestrator.Data.Entities;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.SignalR;
using AudioOrchestrator.Hubs;
using AudioOrchestrator.Contracts;

namespace AudioOrchestrator.Controllers;

[ApiController]
[Route("api/[controller]")]
public class GroupsController : ControllerBase
{
    private readonly IReconciliationService _reconciliation;
    private readonly ISnapcastService _snapcast;
    private readonly OrchestratorDbContext _db;
    private readonly ILogger<GroupsController> _logger;
    private readonly IHubContext<AudioHub, IAudioClient> _hub;
    private readonly FullStateBuilder _stateBuilder;
    private readonly VolumeOrchestratorService _volumeOrchestrator;
    private readonly IHomeAssistantMqttService? _mqttService;

    public GroupsController(
        IReconciliationService reconciliation,
        ISnapcastService snapcast, 
        OrchestratorDbContext db, 
        ILogger<GroupsController> logger,
        IHubContext<AudioHub, IAudioClient> hub,
        FullStateBuilder stateBuilder,
        VolumeOrchestratorService volumeOrchestrator,
        IHomeAssistantMqttService? mqttService = null)
    {
        _reconciliation = reconciliation;
        _snapcast = snapcast;
        _db = db;
        _logger = logger;
        _hub = hub;
        _stateBuilder = stateBuilder;
        _volumeOrchestrator = volumeOrchestrator;
        _mqttService = mqttService;
    }

    private async Task BroadcastStateAsync()
    {
        var state = await _stateBuilder.BuildAsync();
        await _hub.Clients.All.OnFullStateUpdate(state);
        if (_mqttService != null)
        {
            _ = _mqttService.NotifyFullStateAsync(state);
        }
    }

    [HttpGet]
    public async Task<IActionResult> GetGroups()
    {
        var groups = await _db.Groups.ToListAsync();
        var radios = await _db.RadioStreams.ToListAsync();
        var spotifySources = await _db.SpotifySources.ToListAsync();
        var status = await _snapcast.GetStatusAsync();
        
        await _reconciliation.ReconcileSnapcastAsync(groups, radios, spotifySources, status);

        return Ok(new { DbGroups = groups, SnapcastStatus = status });
    }

    [HttpPost]
    public async Task<IActionResult> CreateGroup([FromBody] CreateGroupRequest request)
    {
        var group = new GroupEntity { Name = request.Name };
        _db.Groups.Add(group);
        await _db.SaveChangesAsync();
        await BroadcastStateAsync();
        return Ok(group);
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteGroup(string id)
    {
        var group = await _db.Groups.FirstOrDefaultAsync(g => g.Id == id || g.SnapcastGroupId == id);
        if (group == null) return NotFound();

        // Note: We no longer stop containers here because groups don't 'own' them anymore.
        // The Sources hub manages their lifecycle.
        
        _db.Groups.Remove(group);
        await _db.SaveChangesAsync();
        await BroadcastStateAsync();
        return NoContent();
    }

    [HttpPut("{id}/name")]
    public async Task<IActionResult> RenameGroup(string id, [FromBody] RenameGroupRequest req)
    {
        var group = await _db.Groups.FirstOrDefaultAsync(g => g.Id == id || g.SnapcastGroupId == id);
        if (group == null) return NotFound();

        group.Name = req.Name;
        await _db.SaveChangesAsync();

        if (!string.IsNullOrEmpty(group.SnapcastGroupId)) {
            await _snapcast.SetGroupNameAsync(group.SnapcastGroupId, req.Name);
        }

        // Technically we might want to recreate the LibreSpot container to change its name, 
        // but for MVP updating DB and Snapcast is sufficient.
        await BroadcastStateAsync();
        return Ok(group);
    }

    [HttpPut("{id}/volume")]
    public async Task<IActionResult> SetGroupVolume(string id, [FromBody] VolumeRequest req)
    {
        await _volumeOrchestrator.SetGroupVolumeAsync(id, req.Percent, req.Muted);
        await BroadcastStateAsync();
        return Ok();
    }

    [HttpPut("{id}/clients")]
    public async Task<IActionResult> AssignClients(string id, [FromBody] string[] clientIds)
    {
        var group = await _db.Groups.FindAsync(id);
        if (group == null) return NotFound();
        if (clientIds.Length == 0) return BadRequest("No clients to assign");

        var broadcastService = HttpContext?.RequestServices?.GetService<IBroadcastService>();

        JsonNode? status = null;
        JsonArray? snapGroups = null;
        var sourceSnapGroupIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<GroupEntity> sourceDbGroups = new();
        var acquiredGates = new List<SemaphoreSlim>();
        var involvedGateIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string snapcastGroupId = string.Empty;
        List<string> otherOrchestratedSnapIds = new();

        for (int attempt = 0; attempt < 5; attempt++)
        {
            status = await _snapcast.GetStatusAsync();
            snapGroups = status?["server"]?["groups"]?.AsArray();
            if (snapGroups == null) return StatusCode(500, "Snapserver unreachable");

            sourceSnapGroupIds.Clear();
            foreach (var cId in clientIds)
            {
                var sourceSnapGroup = snapGroups.FirstOrDefault(sg => 
                    sg?["clients"]?.AsArray()?.Any(c => c?["id"]?.GetValue<string>() == cId) == true);
                var sGroupId = sourceSnapGroup?["id"]?.GetValue<string>();
                if (!string.IsNullOrEmpty(sGroupId))
                {
                    sourceSnapGroupIds.Add(sGroupId);
                }
            }

            sourceDbGroups = await _db.Groups
                .Where(g => g.SnapcastGroupId != null && sourceSnapGroupIds.Contains(g.SnapcastGroupId))
                .ToListAsync();

            otherOrchestratedSnapIds = await _db.Groups.Where(g => g.Id != group.Id && g.SnapcastGroupId != null)
                .Select(g => g.SnapcastGroupId!)
                .ToListAsync();

            var resolvedDestId = ResolveSnapcastGroupId(group, snapGroups, clientIds[0], otherOrchestratedSnapIds);
            if (string.IsNullOrEmpty(resolvedDestId))
                return BadRequest("Could not resolve a Snapcast group for this assignment");

            involvedGateIds.Clear();
            involvedGateIds.Add(group.Id);
            involvedGateIds.Add(resolvedDestId);
            if (!string.IsNullOrEmpty(group.SnapcastGroupId)) involvedGateIds.Add(group.SnapcastGroupId);
            foreach (var sgId in sourceSnapGroupIds)
            {
                var matchingDb = sourceDbGroups.FirstOrDefault(g => g.SnapcastGroupId == sgId);
                if (matchingDb != null)
                {
                    involvedGateIds.Add(matchingDb.Id);
                }
                involvedGateIds.Add(sgId);
            }

            var sortedGateIds = involvedGateIds.OrderBy(gid => gid, StringComparer.Ordinal).ToList();
            acquiredGates.Clear();
            if (broadcastService != null)
            {
                foreach (var gid in sortedGateIds)
                {
                    var g = broadcastService.GetGroupGate(gid);
                    if (g != null)
                    {
                        await g.WaitAsync();
                        acquiredGates.Add(g);
                    }
                }
            }

            bool gateRetained = false;
            try
            {
                // Reload destination entity and occupied mappings under the gates
                await _db.Entry(group).ReloadAsync();
                otherOrchestratedSnapIds = await _db.Groups.Where(g => g.Id != group.Id && g.SnapcastGroupId != null)
                    .Select(g => g.SnapcastGroupId!)
                    .ToListAsync();

                // If destination group mapping changed while waiting for gates, retry acquisition if new mapping requires gates
                if (!string.IsNullOrEmpty(group.SnapcastGroupId) && !involvedGateIds.Contains(group.SnapcastGroupId))
                {
                    continue;
                }

                // Verify membership did not shift before gates were acquired
                var freshStatus = await _snapcast.GetStatusAsync();
                var freshSnapGroups = freshStatus?["server"]?["groups"]?.AsArray();
                if (freshSnapGroups == null)
                {
                    return StatusCode(500, "Snapserver unreachable");
                }

                var freshSourceSnapGroupIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var cId in clientIds)
                {
                    var sourceSnapGroup = freshSnapGroups.FirstOrDefault(sg => 
                        sg?["clients"]?.AsArray()?.Any(c => c?["id"]?.GetValue<string>() == cId) == true);
                    var sGroupId = sourceSnapGroup?["id"]?.GetValue<string>();
                    if (!string.IsNullOrEmpty(sGroupId))
                    {
                        freshSourceSnapGroupIds.Add(sGroupId);
                    }
                }

                if (!freshSourceSnapGroupIds.SetEquals(sourceSnapGroupIds))
                {
                    continue;
                }

                var freshSourceDbGroups = await _db.Groups
                    .Where(g => g.SnapcastGroupId != null && freshSourceSnapGroupIds.Contains(g.SnapcastGroupId))
                    .ToListAsync();
                if (freshSourceDbGroups.Any(dbg => !involvedGateIds.Contains(dbg.Id)))
                {
                    continue;
                }
                sourceDbGroups = freshSourceDbGroups;

                var freshDestId = ResolveSnapcastGroupId(group, freshSnapGroups, clientIds[0], otherOrchestratedSnapIds);
                if (string.IsNullOrEmpty(freshDestId) || !involvedGateIds.Contains(freshDestId))
                {
                    continue;
                }

                // Check conflict on destination AND all sources BEFORE any pruning or client mutation
                if (broadcastService?.IsGroupActiveInBroadcast(group.Id, freshDestId) == true ||
                    broadcastService?.IsGroupActiveInBroadcast(null, freshDestId) == true)
                {
                    return Conflict("Membership changes cannot be performed while the resolved group is actively playing a broadcast.");
                }

                if (broadcastService?.IsGroupActiveInBroadcast(group.Id, group.SnapcastGroupId) == true)
                {
                    return Conflict("Membership changes cannot be performed while the group is actively playing a broadcast.");
                }

                bool sourceBroadcasting = false;
                foreach (var sgId in sourceSnapGroupIds)
                {
                    var matchingDb = sourceDbGroups.FirstOrDefault(g => g.SnapcastGroupId == sgId);
                    if (broadcastService?.IsGroupActiveInBroadcast(matchingDb?.Id, sgId) == true)
                    {
                        sourceBroadcasting = true;
                        break;
                    }
                }
                if (sourceBroadcasting)
                {
                    return Conflict("Membership changes cannot be performed while a source group is actively playing a broadcast.");
                }

                status = freshStatus;
                snapGroups = freshSnapGroups;
                snapcastGroupId = freshDestId;
                gateRetained = true;
                break;
            }
            finally
            {
                if (!gateRetained)
                {
                    foreach (var g in acquiredGates) g.Release();
                    acquiredGates.Clear();
                }
            }
        }

        if (acquiredGates.Count == 0 && broadcastService != null)
        {
            return StatusCode(503, "Could not acquire group locks due to concurrent membership changes");
        }

        try
        {
            // 1. PRUNING PHASE: Extract moving clients from any existing sibling groups
            // This ensures that dragging ONE client doesn't hijack its roommates.
            if (snapGroups == null) return StatusCode(500, "Snapserver unreachable");

            var processedSourceGroupIds = new HashSet<string>();
            foreach (var cId in clientIds)
            {
                var sourceSnapGroup = snapGroups.FirstOrDefault(sg => 
                    sg?["clients"]?.AsArray()?.Any(c => c?["id"]?.GetValue<string>() == cId) == true);
                
                if (sourceSnapGroup == null) continue;
                var sGroupId = sourceSnapGroup["id"]?.GetValue<string>();
                if (string.IsNullOrEmpty(sGroupId) || !processedSourceGroupIds.Add(sGroupId)) continue;

                // Find all clients in this source group that are NOT part of the moving clientIds
                var remainingClients = sourceSnapGroup["clients"]?.AsArray()
                    ?.Select(c => c?["id"]?.GetValue<string>())
                    .Where(cid => !string.IsNullOrEmpty(cid) && !clientIds.Contains(cid!))
                    .ToList();

                // If there are other clients staying in the source group, keep only them
                if (remainingClients != null && remainingClients.Count > 0)
                {
                    await _snapcast.SetGroupClientsAsync(sGroupId, remainingClients.ToArray()!);
                }
            }

            // 2. POST-PRUNING RESOLUTION: Re-resolve destination and sources from post-pruning status
            try {
                status = await _snapcast.GetStatusAsync();
                if (status != null) snapGroups = status["server"]?["groups"]?.AsArray();
            } catch (Exception ex) {
                _logger.LogWarning($"Intermediate status refresh failed during assignment: {ex.Message}. Proceeding with cached info.");
            }

            if (snapGroups == null) return StatusCode(500, "Snapserver unreachable");

            bool postPruneResolved = false;
            for (int postPruneAttempt = 0; postPruneAttempt < 5; postPruneAttempt++)
            {
                otherOrchestratedSnapIds = await _db.Groups.Where(g => g.Id != group.Id && g.SnapcastGroupId != null)
                    .Select(g => g.SnapcastGroupId!)
                    .ToListAsync();
                var postPruneDestId = ResolveSnapcastGroupId(group, snapGroups, clientIds[0], otherOrchestratedSnapIds);
                if (string.IsNullOrEmpty(postPruneDestId))
                    return BadRequest("Could not resolve a Snapcast group for this assignment");

                var currentSourceSnapGroupIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var cId in clientIds)
                {
                    var sourceSnapGroup = snapGroups.FirstOrDefault(sg => 
                        sg?["clients"]?.AsArray()?.Any(c => c?["id"]?.GetValue<string>() == cId) == true);
                    var sGroupId = sourceSnapGroup?["id"]?.GetValue<string>();
                    if (!string.IsNullOrEmpty(sGroupId))
                    {
                        currentSourceSnapGroupIds.Add(sGroupId);
                    }
                }

                var requiredGateIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { group.Id, postPruneDestId };
                foreach (var s in currentSourceSnapGroupIds) requiredGateIds.Add(s);
                if (!string.IsNullOrEmpty(group.SnapcastGroupId)) requiredGateIds.Add(group.SnapcastGroupId);

                var currentSourceDbGroups = await _db.Groups.Where(g => g.Id != group.Id && g.SnapcastGroupId != null && currentSourceSnapGroupIds.Contains(g.SnapcastGroupId)).ToListAsync();
                foreach (var dbg in currentSourceDbGroups) requiredGateIds.Add(dbg.Id);

                if (!requiredGateIds.IsSubsetOf(involvedGateIds))
                {
                    foreach (var g in acquiredGates) g.Release();
                    acquiredGates.Clear();
                    involvedGateIds = new HashSet<string>(requiredGateIds, StringComparer.OrdinalIgnoreCase);

                    var reacquireSorted = involvedGateIds.OrderBy(gid => gid, StringComparer.Ordinal).ToList();
                    if (broadcastService != null)
                    {
                        foreach (var gid in reacquireSorted)
                        {
                            var g = broadcastService.GetGroupGate(gid);
                            if (g != null)
                            {
                                await g.WaitAsync();
                                acquiredGates.Add(g);
                            }
                        }
                    }

                    status = await _snapcast.GetStatusAsync();
                    snapGroups = status?["server"]?["groups"]?.AsArray();
                    if (snapGroups == null) return StatusCode(500, "Snapserver unreachable");
                    continue;
                }

                if (broadcastService?.IsGroupActiveInBroadcast(group.Id, postPruneDestId) == true ||
                    broadcastService?.IsGroupActiveInBroadcast(null, postPruneDestId) == true ||
                    broadcastService?.IsGroupActiveInBroadcast(group.Id, group.SnapcastGroupId) == true)
                {
                    return Conflict("Membership changes cannot be performed while the resolved destination group is actively playing a broadcast.");
                }

                bool sourceBroadcasting = false;
                foreach (var sgId in currentSourceSnapGroupIds)
                {
                    var matchingDb = currentSourceDbGroups.FirstOrDefault(g => g.SnapcastGroupId == sgId);
                    if (broadcastService?.IsGroupActiveInBroadcast(matchingDb?.Id, sgId) == true ||
                        broadcastService?.IsGroupActiveInBroadcast(null, sgId) == true)
                    {
                        sourceBroadcasting = true;
                        break;
                    }
                }
                if (sourceBroadcasting)
                {
                    return Conflict("Membership changes cannot be performed while a source group is actively playing a broadcast.");
                }

                snapcastGroupId = postPruneDestId;
                postPruneResolved = true;
                break;
            }

            if (!postPruneResolved || string.IsNullOrEmpty(snapcastGroupId))
            {
                return StatusCode(503, "Could not acquire stable group locks post-pruning due to concurrent membership changes");
            }

            // 3. Persist the resolved mapping if it changed
            if (group.SnapcastGroupId != snapcastGroupId)
            {
                // EXCLUSIVITY ENFORCEMENT: If another group was using this Snapcast ID, they must let it go.
                var otherGroupsWithSameId = await _db.Groups.Where(g => g.Id != group.Id && g.SnapcastGroupId == snapcastGroupId).ToListAsync();
                foreach (var og in otherGroupsWithSameId) {
                    og.SnapcastGroupId = null;
                }

                group.SnapcastGroupId = snapcastGroupId;
                await _db.SaveChangesAsync();
            }

            // 4. MERGE PHASE: get existing clients in target group, add new ones
            var targetSnapGroup = snapGroups.FirstOrDefault(g => g?["id"]?.GetValue<string>() == snapcastGroupId);
            var mergedClients = targetSnapGroup?["clients"]?.AsArray()
                ?.Select(c => c?["id"]?.GetValue<string>())
                .Where(cid => !string.IsNullOrEmpty(cid))
                .ToList() ?? new List<string?>();

            foreach (var cId in clientIds)
            {
                if (!mergedClients.Contains(cId))
                    mergedClients.Add(cId);
            }

            await _snapcast.SetGroupClientsAsync(snapcastGroupId, mergedClients.ToArray()!);

            // 4. RE-RESOLUTION PHASE: Snapserver is dynamic. 
            // Adding a client might have caused the group ID to change or rotate!
            // This refresh is now NON-FATAL. If it glitches, we allow the request to succeed
            // and let the 2s background reconciliation handle the final wiring.
            try {
                status = await _snapcast.GetStatusAsync();
                snapGroups = status?["server"]?["groups"]?.AsArray();
                if (snapGroups != null) {
                    var freshId = ResolveSnapcastGroupId(group, snapGroups, clientIds[0], otherOrchestratedSnapIds);
                    if (!string.IsNullOrEmpty(freshId)) {
                        if (snapcastGroupId != freshId) {
                            _logger.LogInformation($"Group ID rotated from {snapcastGroupId} to {freshId} after client assignment.");

                            if (!involvedGateIds.Contains(freshId))
                            {
                                foreach (var g in acquiredGates) g.Release();
                                acquiredGates.Clear();
                                involvedGateIds.Add(freshId);

                                var reacquireSorted = involvedGateIds.OrderBy(gid => gid, StringComparer.Ordinal).ToList();
                                if (broadcastService != null)
                                {
                                    foreach (var gid in reacquireSorted)
                                    {
                                        var g = broadcastService.GetGroupGate(gid);
                                        if (g != null)
                                        {
                                            await g.WaitAsync();
                                            acquiredGates.Add(g);
                                        }
                                    }
                                }
                            }

                            if (broadcastService?.IsGroupActiveInBroadcast(group.Id, freshId) == true ||
                                broadcastService?.IsGroupActiveInBroadcast(null, freshId) == true)
                            {
                                return Conflict("A broadcast session became active on the newly resolved group during client assignment.");
                            }

                            snapcastGroupId = freshId;
                            group.SnapcastGroupId = snapcastGroupId;
                            await _db.SaveChangesAsync();
                        }
                    }
                }

                // 5. CONFIGURATION PHASE: Configure group identity and stream
                // Failure here is also non-fatal since reconciliation will fix it.
                try {
                    await _snapcast.SetGroupNameAsync(snapcastGroupId, group.Name);
                } catch (Exception ex) {
                    _logger.LogWarning($"Non-critical failure setting group name for {snapcastGroupId}: {ex.Message}");
                }

                bool isBroadcasting = broadcastService?.IsGroupActiveInBroadcast(group.Id, snapcastGroupId) == true;
                if (!isBroadcasting && !string.IsNullOrEmpty(group.CurrentStreamId))
                {
                    try { 
                        await _snapcast.SetGroupStreamAsync(snapcastGroupId, group.CurrentStreamId); 
                    }
                    catch (Exception ex) { 
                        _logger.LogWarning($"Failure setting stream for {snapcastGroupId}: {ex.Message}. It will be auto-corrected by background reconciliation.");
                    }
                }

            } catch (Exception ex) {
                _logger.LogWarning($"Assignment confirmation check failed: {ex.Message}. The room likely moved successfully; background reconciliation will verify.");
            }
        }
        finally
        {
            foreach (var g in acquiredGates)
            {
                g.Release();
            }
        }

        // 6. VOLUME PHASE: Recalculate and push group volume to the newly assigned clients
        // Performed AFTER releasing acquired gates because RecalculateAndPushGroupAsync
        // internally acquires the group gate (avoiding non-reentrant SemaphoreSlim deadlock).
        try {
            await _volumeOrchestrator.RecalculateAndPushGroupAsync(group.Id);
        } catch (Exception ex) {
            _logger.LogWarning($"Failure recalculating group volume for {group.Id}: {ex.Message}");
        }

        await BroadcastStateAsync();
        return Ok();
    }

    /// <summary>
    /// Resolves a valid current Snapcast group ID for an orchestrator group.
    /// Priority: stored ID (if still valid) → group playing our stream → first client's current group.
    /// </summary>
    private static string? ResolveSnapcastGroupId(GroupEntity group, System.Text.Json.Nodes.JsonArray snapGroups, string firstClientId, List<string> occupiedSnapIds)
    {
        // 1. Check if the stored ID still exists and is not currently hijacked by someone else
        if (!string.IsNullOrEmpty(group.SnapcastGroupId) && !occupiedSnapIds.Contains(group.SnapcastGroupId!))
        {
            if (snapGroups.Any(g => g?["id"]?.GetValue<string>() == group.SnapcastGroupId))
                return group.SnapcastGroupId;
        }

        // 2. Find a group already playing our stream that isn't occupied
        if (!string.IsNullOrEmpty(group.CurrentStreamId) && group.CurrentStreamId != "default")
        {
            foreach (var sg in snapGroups)
            {
                var sid = sg?["id"]?.GetValue<string>();
                if (sid != null && !occupiedSnapIds.Contains(sid) && sg?["stream_id"]?.GetValue<string>() == group.CurrentStreamId)
                    return sid;
            }
        }

        // 3. Fall back to the first client's current group.
        // HIJACK ALLOWED: If we're moving a room, it's always legal to take its current hardware link,
        // even if another orchestrated group 'owns' it (the loop at line 296 handles the cleanup).
        foreach (var sg in snapGroups)
        {
            var sid = sg?["id"]?.GetValue<string>();
            var clients = sg?["clients"]?.AsArray();
            if (sid == null || clients == null) continue;
            
            if (clients.Any(c => c?["id"]?.GetValue<string>() == firstClientId))
                return sid;
        }

        // 4. If all else fails, pick any unoccupied orphan group
        foreach (var sg in snapGroups)
        {
            var sid = sg?["id"]?.GetValue<string>();
            if (sid != null && !occupiedSnapIds.Contains(sid)) return sid;
        }

        // 5. DESPERATION PASS: Pick any group serving 'default' (silence), even if earmarked
        foreach (var sg in snapGroups)
        {
            if (sg?["stream_id"]?.GetValue<string>() == "default")
                return sg?["id"]?.GetValue<string>();
        }

        return null;
    }

    [HttpPut("{id}/stream")]
    public async Task<IActionResult> SetStream(string id, [FromBody] SetStreamRequest req)
    {
        var group = await _db.Groups.FirstOrDefaultAsync(g => g.Id == id || g.SnapcastGroupId == id);
        if (group == null) return NotFound();

        // If 'No active stream' is selected (empty string), we fall back to the system 'default' (silence).
        var effectiveStreamId = string.IsNullOrEmpty(req.StreamId) ? "default" : req.StreamId;

        var broadcastService = HttpContext?.RequestServices?.GetService<IBroadcastService>();
        var gate = broadcastService?.GetGroupGate(group.Id);
        if (gate != null) await gate.WaitAsync();

        bool shouldRecalculateOutsideGate = false;
        bool syncToSpotify = false;

        try
        {
            await _db.Entry(group).ReloadAsync();
            group.CurrentStreamId = effectiveStreamId;
            await _db.SaveChangesAsync();

            bool isBroadcasting = broadcastService?.IsGroupActiveInBroadcast(group.Id, group.SnapcastGroupId) == true;

            if (!string.IsNullOrEmpty(group.SnapcastGroupId) && !isBroadcasting) {
                await _snapcast.SetGroupStreamAsync(group.SnapcastGroupId, effectiveStreamId);
            }

            // If we switched TO a Spotify stream, lower group volume if the target is quieter,
            // never increase it, and push our lower volume back to Spotify/siblings if needed.
            if (effectiveStreamId.StartsWith(OrchestratorConstants.SpotifyPrefix))
            {
                var sourceId = effectiveStreamId.Replace(OrchestratorConstants.SpotifyPrefix, "");
                var source = await _db.SpotifySources.FindAsync(sourceId);
                var activeSiblings = (await _db.Groups.Where(g => g.Id != group.Id && g.CurrentStreamId == effectiveStreamId).ToListAsync())
                    .Where(g => broadcastService?.IsGroupActiveInBroadcast(g.Id, g.SnapcastGroupId) != true)
                    .ToList();
                int? activeSiblingVolume = activeSiblings.Count > 0 ? activeSiblings.Min(g => g.MasterVolume) : null;
                var (targetVolume, shouldSyncToSpotify) = VolumeOrchestratorService.ResolveSpotifyStreamSwitchVolume(
                    group.MasterVolume,
                    activeSiblingVolume,
                    source?.IsActive == true,
                    source?.MasterVolume);

                // Recheck broadcast ownership under the gate before adopting or deferring
                isBroadcasting = broadcastService?.IsGroupActiveInBroadcast(group.Id, group.SnapcastGroupId) == true;
                if (isBroadcasting)
                {
                    if (group.MasterVolume != targetVolume)
                    {
                        group.MasterVolume = targetVolume;
                        await _db.SaveChangesAsync();
                        await _hub.Clients.All.OnGroupVolumeChanged(group.Id, group.MasterVolume, group.IsMuted);
                    }
                    broadcastService?.MarkDeferredVolumeUpdate(group.Id, group.SnapcastGroupId);
                }
                else
                {
                    // Persist lowered volume under the original gate
                    if (group.MasterVolume != targetVolume)
                    {
                        group.MasterVolume = targetVolume;
                        await _db.SaveChangesAsync();
                        await _hub.Clients.All.OnGroupVolumeChanged(group.Id, group.MasterVolume, group.IsMuted);
                        shouldRecalculateOutsideGate = true;
                    }

                    if (shouldSyncToSpotify)
                    {
                        syncToSpotify = true;
                    }
                }
            }
        }
        finally
        {
            gate?.Release();
        }

        if (shouldRecalculateOutsideGate)
        {
            await _volumeOrchestrator.RecalculateAndPushGroupAsync(group.Id);
        }
        else if (syncToSpotify)
        {
            await _volumeOrchestrator.SyncSpotifySourceAndSiblingsAsync(group.Id, effectiveStreamId, group.MasterVolume);
        }
        
        await BroadcastStateAsync();
        return Ok();
    }
}

public class CreateGroupRequest { public string Name { get; set; } = string.Empty; }
public class SetStreamRequest { public string StreamId { get; set; } = string.Empty; }
public class RenameGroupRequest { public string Name { get; set; } = string.Empty; }
