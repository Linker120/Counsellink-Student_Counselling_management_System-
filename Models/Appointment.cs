using System;
using System.ComponentModel.DataAnnotations;

namespace CounselLinkWeb.Models
{
    
    
    public class Appointment
    {
        public int AppointmentId { get; set; }

        [Required(ErrorMessage = "Please select a Student.")]
        [Display(Name = "Student")]
        public int? StudentId { get; set; }

        [Required(ErrorMessage = "Please select a Counsellor.")]
        [Display(Name = "Counsellor")]
        public int? CounsellorId { get; set; }

        [Required(ErrorMessage = "Date is required.")]
        [DataType(DataType.Date)]
        [Display(Name = "Date")]
        public DateTime? AppointmentDate { get; set; }

        [Required(ErrorMessage = "Time is required.")]
        [DataType(DataType.Time)]
        [Display(Name = "Time")]
        public TimeSpan? AppointmentTime { get; set; }

        
        public string Status { get; set; } = "Pending";

        [Required(ErrorMessage = "Reason is required.")]
        [StringLength(255, MinimumLength = 3, ErrorMessage = "Reason must be between 3 and 255 characters.")]
        public string Reason { get; set; }

        [StringLength(255, MinimumLength = 3, ErrorMessage = "Cancellation reason must be between 3 and 255 characters.")]
        [Display(Name = "Cancellation reason")]
        public string CancellationReason { get; set; }



        public string StudentName { get; set; }
        public string StudentRegistrationNumber { get; set; }
        public string CounsellorName { get; set; }

        
        public bool IsFinished
        {
            get { return Status == "Completed" || Status == "Cancelled" || Status == "No-show"; }
        }
    }
}
