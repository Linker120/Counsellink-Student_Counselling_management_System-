using System;
using System.ComponentModel.DataAnnotations;

namespace CounselLinkWeb.Models
{
    public class FollowUp
    {
        public int FollowUpId { get; set; }
        public int SessionId { get; set; }
        public int StudentId { get; set; }
        public int CounsellorId { get; set; }

        [Required(ErrorMessage = "Due date is required.")]
        [DataType(DataType.Date)]
        [Display(Name = "Due date")]
        public DateTime? DueDate { get; set; }

        [Required(ErrorMessage = "Description is required.")]
        [StringLength(1000, MinimumLength = 3, ErrorMessage = "Description must be between 3 and 1000 characters.")]
        public string Description { get; set; }

        public bool IsCompleted { get; set; }
        public DateTime? CompletedAt { get; set; }
        public DateTime? CreatedAt { get; set; }
        public string StudentName { get; set; }

        public string Label
        {
            get
            {
                if (IsCompleted) return "Completed";
                if (!DueDate.HasValue) return "Upcoming";
                if (DueDate.Value.Date < DateTime.Today) return "Overdue";
                if (DueDate.Value.Date == DateTime.Today) return "Due today";
                return "Upcoming";
            }
        }
    }
}
