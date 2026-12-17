using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SalesApp.Data;
using SalesApp.Models;

namespace SalesApp.Services
{
    public class UserScopeService : IUserScopeService
    {
        private readonly AppDbContext _context;

        public UserScopeService(AppDbContext context)
        {
            _context = context;
        }

        public async Task<UserScopeContext> GetContractScopeAsync(ClaimsPrincipal user)
        {
            var context = new UserScopeContext();
            
            // Unauthenticated
            if (user?.Identity == null || !user.Identity.IsAuthenticated)
                return context;

            var roleIdClaim = user.FindFirst("role_id")?.Value;
                
            // RoleId 1 represents superadmin in our system
            if (roleIdClaim == "1")
            {
                context.IsGlobal = true;
                context.IsResolved = true;
                return context;
            }

            var userIdClaim = user.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!Guid.TryParse(userIdClaim, out var currentUserId))
                return context;

            // PERFORMANCE OPTIMIZATION:
            // Prevent N+1 and Over-selecting (SELECT *) by ONLY downloading the Id, InternalId and ParentUserId.
            // NOTE: Inactive users are included so their contracts remain visible to superiors in the hierarchy.
            var allHierarchyLinks = await _context.Users
                .AsNoTracking()
                .Select(u => new { u.Id, u.InternalId, u.ParentUserId })
                .ToListAsync();

            var idToInternalId = allHierarchyLinks.ToDictionary(x => x.Id, x => x.InternalId);

            // Build dictionary for fast O(1) adjacency list lookup
            var childrenMap = new Dictionary<Guid, List<Guid>>();
            foreach (var link in allHierarchyLinks)
            {
                if (link.ParentUserId.HasValue)
                {
                    if (!childrenMap.ContainsKey(link.ParentUserId.Value))
                        childrenMap[link.ParentUserId.Value] = new List<Guid>();
                    
                    childrenMap[link.ParentUserId.Value].Add(link.Id);
                }
            }

            // Traverse to gather all descendant distinct IDs including the admin themselves
            var allowedUserIds = new HashSet<Guid> { currentUserId };
            var allowedUserInternalIds = new HashSet<int>();
            var hasCurrentInternalId = idToInternalId.TryGetValue(currentUserId, out var currentInternalId);
            if (hasCurrentInternalId)
            {
                allowedUserInternalIds.Add(currentInternalId);
            }

            var queue = new Queue<Guid>();
            queue.Enqueue(currentUserId);

            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                if (childrenMap.TryGetValue(current, out var children))
                {
                    foreach (var childId in children)
                    {
                        if (allowedUserIds.Add(childId))
                        {
                            if (idToInternalId.TryGetValue(childId, out var childInternalId))
                            {
                                allowedUserInternalIds.Add(childInternalId);
                            }
                            queue.Enqueue(childId);
                        }
                    }
                }
            }

            context.AllowedUserIds = allowedUserIds;
            context.AllowedUserInternalIds = allowedUserInternalIds;

            // Fetch teams managed or owned by hierarchy members
            var allowedTeamIds = await _context.Teams
                .AsNoTracking()
                .Where(t => t.IsActive && (
                    (t.OwnerUserInternalId.HasValue && allowedUserInternalIds.Contains(t.OwnerUserInternalId.Value)) ||
                    t.UserTeams.Any(ut => allowedUserInternalIds.Contains(ut.UserInternalId))
                ))
                .Select(t => t.Id)
                .Distinct()
                .ToListAsync();

            context.AllowedTeamIds = new HashSet<int>(allowedTeamIds);

            // Fetch Matricula numbers and IDs associated with these AllowedUserInternalIds in ONE efficient query
            var now = DateTime.UtcNow;

            var scopedMatriculas = allowedUserInternalIds.Count > 0
                ? await _context.UserMatriculas
                    .AsNoTracking()
                    .Where(m => m.IsActive &&
                                (m.EndDate == null || m.EndDate > now) &&
                                allowedUserInternalIds.Contains(m.UserInternalId))
                    .Select(m => new
                    {
                        m.MatriculaId,
                        m.Matricula.MatriculaNumber,
                        m.UserInternalId,
                        m.IsOwner
                    })
                    .ToListAsync()
                : new();

            context.AllowedMatriculaIds = scopedMatriculas.Select(m => m.MatriculaId).ToHashSet();
            context.AllowedMatriculas = scopedMatriculas.Select(m => m.MatriculaNumber).ToHashSet();

            if (hasCurrentInternalId)
            {
                var adminMatriculas = scopedMatriculas.Where(m => m.UserInternalId == currentInternalId).ToList();
                context.AdminOwnedMatriculaIds = adminMatriculas.Where(m => m.IsOwner).Select(m => m.MatriculaId).ToHashSet();
                context.AdminOwnedMatriculas = adminMatriculas.Where(m => m.IsOwner).Select(m => m.MatriculaNumber).ToHashSet();
                context.AdminLinkedMatriculaIds = adminMatriculas.Select(m => m.MatriculaId).ToHashSet();
                context.AdminLinkedMatriculas = adminMatriculas.Select(m => m.MatriculaNumber).ToHashSet();
            }

            if (context.AllowedTeamIds.Count > 0)
            {
                var externalTenures = await _context.UserTeams
                    .AsNoTracking()
                    .Where(ut => context.AllowedTeamIds.Contains(ut.TeamId) &&
                                 !allowedUserInternalIds.Contains(ut.UserInternalId))
                    .Select(ut => new { ut.UserInternalId, ut.StartDate, ut.EndDate })
                    .ToListAsync();

                context.ExternalTeamTenures = externalTenures
                    .Select(ut => new ExternalTeamTenure(
                        ut.UserInternalId,
                        ut.StartDate.Date,
                        ut.EndDate.HasValue ? ut.EndDate.Value.Date.AddDays(1) : (DateTime?)null))
                    .Distinct()
                    .ToList();
            }

            context.IsResolved = true;
            return context;
        }
    }
}
