using System.ComponentModel.DataAnnotations;

namespace CounselLinkWeb.Models
{
    
    public class Counsellor
    {
        public int CounsellorId { get; set; }

        
        [Display(Name = "Login Account")]
        public int? UserId { get; set; }

        [Display(Name = "New Login Username")]
        [StringLength(50, MinimumLength = 3, ErrorMessage = "Username must be between 3 and 50 characters.")]
        public string NewUsername { get; set; }

        [Display(Name = "New Login Password")]
        [StringLength(100, MinimumLength = 6, ErrorMessage = "Password must be at least 6 characters.")]
        [DataType(DataType.Password)]
        public string NewPassword { get; set; }

        [Required(ErrorMessage = "Employee Number is required.")]
        [StringLength(50)]
        [Display(Name = "Employee Number")]
        public string EmployeeNumber { get; set; }

        [Required(ErrorMessage = "First Name is required.")]
        [StringLength(100)]
        [Display(Name = "First Name")]
        public string FirstName { get; set; }

        [Required(ErrorMessage = "Last Name is required.")]
        [StringLength(100)]
        [Display(Name = "Last Name")]
        public string LastName { get; set; }

        [Required(ErrorMessage = "Please select a Gender.")]
        public string Gender { get; set; }

        [Required(ErrorMessage = "Email is required.")]
        [EmailAddress(ErrorMessage = "Please enter a valid email address, e.g. name@example.com.")]
        public string Email { get; set; }

        [Required(ErrorMessage = "Phone Number is required.")]
        [RegularExpression(@"^(07[2389][0-9]{7}|\+?2507[2389][0-9]{7})$", ErrorMessage = "Enter a Rwanda phone number starting with 078, 079, 073 or 072, optionally with the +250 country code.")]
        [Display(Name = "Phone Number")]
        public string PhoneNumber { get; set; }

        [StringLength(100)]
        public string Qualification { get; set; }

        
        [Required(ErrorMessage = "Please select a Specialization.")]
        public string Specialization { get; set; }

        [StringLength(100)]
        [Display(Name = "Office")]
        public string OfficeLocation { get; set; }

        [Display(Name = "Active")]
        public bool IsActive { get; set; } = true;

        public int AppointmentCount { get; set; }
        public string Username { get; set; }
        public string WorkingHours { get; set; }

        public string FullName
        {
            get { return FirstName + " " + LastName; }
        }
    }
}
