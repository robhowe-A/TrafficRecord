//--Copyright (c) 2025-2026 Robert A. Howell

using System.ComponentModel.DataAnnotations.Schema;

namespace TrafficRecord.Models
{
    public class User_Agent
    {
        public int AgentId { get; private set; }
        public string UserAgentFull { get; set; } = string.Empty;
        public int? Count { get; set; }
        public string? Browser { get; set; }
        public DateTime? CreatedDate { get; set; } = DateTime.Now;
        public string? BrowserVersion { get; set; }
    };
    
    public class Anonymous_User
    {
        public int AnonymousUserId { get; private set; }
        public int UserAgentId { get; set; }

        public required string IpAddrHash { get; set; }
        public DateTime? CreatedDate { get; set; } = DateTime.Now;
        public DateTime? LastAccessed { get; set; } = DateTime.Now;
    };

    [Table("Access_Record")]
    public class Access_Record
    {
        public int AnonymousUserId { get; set; }
        public int UserAgentId { get; set; }
        
        public Guid? TransactionId { get; set; } = Guid.NewGuid();
        public DateTime? LastAccessed { get; set; } = DateTime.Now;
        public string? Site { get; set; }
        public string? URI { get; set; }
        public string? UriQuery { get; set; }
        [Column("Connection.Id")]
        public string? ConnectionId { get; set; }
        public DateTime LastModified { get; set; }
    };

    [Table("Access_Record_Transaction")]
    public class Access_Record_Transaction
    {
        public Guid TransactionId { get; set; }
        public int AnonymousUserId { get; set; }
        public int UserAgentId { get; set; }

        public DateTime? LastAccessed { get; set; } = DateTime.Now;
        public string? Site { get; set; }
        public string? URI { get; set; }
        public string? UriQuery { get; set; }
        [Column("Connection.Id")]
        public string? ConnectionId { get; set; }
        public DateTime LastModified { get; set; }
    };
}
