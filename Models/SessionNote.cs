using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace CounselLinkWeb.Models
{
    
    
    public class SessionNote
    {
        public int SessionId { get; set; }
        public int AppointmentId { get; set; }
        public int CounsellorId { get; set; }
        public int StudentId { get; set; }

        
        [Required(ErrorMessage = "Please select an Issue Type.")]
        [Display(Name = "Issue Type")]
        public string IssueType { get; set; }

        [Required(ErrorMessage = "Notes are required.")]
        [StringLength(5000, MinimumLength = 5, ErrorMessage = "Notes must be at least 5 characters.")]
        [Display(Name = "Session Notes")]
        public string NoteContent { get; set; }

        [StringLength(2000)]
        public string Recommendation { get; set; }

        
        public string StudentName { get; set; }
        public DateTime? AppointmentDate { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public List<SessionNote> PreviousNotes { get; set; } = new List<SessionNote>();
    }

    
    public class ReportRow
    {
        public string Label { get; set; }
        public int Count { get; set; }
    }
}
