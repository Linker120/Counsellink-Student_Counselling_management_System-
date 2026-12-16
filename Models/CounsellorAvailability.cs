using System;
using System.ComponentModel.DataAnnotations;

namespace CounselLinkWeb.Models
{
    public class CounsellorAvailability
    {
        public int AvailabilityId { get; set; }
        public int CounsellorId { get; set; }

        [Required(ErrorMessage = "Please select a weekday.")]
        [Display(Name = "Day")]
        public string DayOfWeek { get; set; }

        [Required(ErrorMessage = "Start time is required.")]
        [DataType(DataType.Time)]
        [Display(Name = "Start time")]
        public TimeSpan? StartTime { get; set; }

        [Required(ErrorMessage = "End time is required.")]
        [DataType(DataType.Time)]
        [Display(Name = "End time")]
        public TimeSpan? EndTime { get; set; }
    }
}
