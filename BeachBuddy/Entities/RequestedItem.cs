using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace BeachBuddy.Entities
{
    public class RequestedItem
    {
        [Key]
        public Guid Id { get; set; }
        
        [Required]
        [MaxLength(50)]
        public string Name { get; set; }
        
        public int Count { get; set; }
        
        public Guid? RequestedByUserId { get; set; }
        
        public User RequestedByUser { get; set; }

        public bool IsRequestCompleted { get; set; }
        
        public DateTimeOffset CreatedDateTime { get; set; }

        public DateTimeOffset? CompletedDateTime { get; set; }

        // Null until the first V2 change. A stale legacy writer cannot overwrite a claimed row.
        [JsonIgnore, ConcurrencyCheck]
        public int? BeachListVersion { get; set; }

        [JsonIgnore]
        public Guid? CompletedByMemberId { get; set; }

        [JsonIgnore]
        public DateTimeOffset? RemovedAt { get; set; }
    }
}