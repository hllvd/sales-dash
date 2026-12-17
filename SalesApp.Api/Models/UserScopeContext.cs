using System;
using System.Collections.Generic;

namespace SalesApp.Models
{
    public sealed record ExternalTeamTenure(int UserInternalId, DateTime StartDate, DateTime? EndDateExclusive);

    public class UserScopeContext
    {
        public bool IsGlobal { get; set; } = false;
        public bool IsResolved { get; set; } = false;
        public HashSet<Guid> AllowedUserIds { get; set; } = new HashSet<Guid>();
        public HashSet<int> AllowedUserInternalIds { get; set; } = new HashSet<int>();
        public HashSet<string> AllowedMatriculas { get; set; } = new HashSet<string>();
        public HashSet<int> AllowedMatriculaIds { get; set; } = new HashSet<int>();
        public HashSet<string> AdminLinkedMatriculas { get; set; } = new HashSet<string>();
        public HashSet<int> AdminLinkedMatriculaIds { get; set; } = new HashSet<int>();
        public HashSet<string> AdminOwnedMatriculas { get; set; } = new HashSet<string>();
        public HashSet<int> AdminOwnedMatriculaIds { get; set; } = new HashSet<int>();
        public HashSet<int> AllowedTeamIds { get; set; } = new HashSet<int>();
        public List<ExternalTeamTenure> ExternalTeamTenures { get; set; } = new List<ExternalTeamTenure>();
    }
}
