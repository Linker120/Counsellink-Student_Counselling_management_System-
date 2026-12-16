using System;
using System.ComponentModel.DataAnnotations;

namespace CounselLinkWeb.Models
{
    
    
    public class Student
    {
        public int StudentId { get; set; }

        
        [Display(Name = "Login Account")]
        public int? UserId { get; set; }

        [Required(ErrorMessage = "Registration Number is required.")]
        [StringLength(50, ErrorMessage = "Registration Number must be 50 characters or less.")]
        [Display(Name = "Registration Number")]
        public string RegistrationNumber { get; set; }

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

        
        [DataType(DataType.Date)]
        [Display(Name = "Date of Birth")]
        public DateTime? DateOfBirth { get; set; }

        [Required(ErrorMessage = "Email is required.")]
        [EmailAddress(ErrorMessage = "Please enter a valid email address, e.g. name@example.com.")]
        public string Email { get; set; }

        
        [Required(ErrorMessage = "Phone Number is required.")]
        [RegularExpression(@"^(07[2389][0-9]{7}|\+?2507[2389][0-9]{7})$",
            ErrorMessage = "Enter a Rwanda phone number starting with 078, 079, 073 or 072, optionally with the +250 country code.")]
        [Display(Name = "Phone Number")]
        public string PhoneNumber { get; set; }

        [Required(ErrorMessage = "Please select a Faculty.")]
        [StringLength(100)]
        public string Faculty { get; set; }

        
        [Required(ErrorMessage = "Please select an Academic Year.")]
        [Range(2000, 2100, ErrorMessage = "Please select an Academic Year from the list.")]
        [Display(Name = "Academic Year")]
        public int? AcademicYear { get; set; }

        
        
        public string AcademicYearText
        {
            get
            {
                if (AcademicYear >= 2000)
                {
                    return AcademicYear + "-" + (AcademicYear + 1);
                }
                return "Year " + AcademicYear;
            }
        }

        [Display(Name = "Active")]
        public bool IsActive { get; set; } = true;

        
        public string FullName
        {
            get { return FirstName + " " + LastName; }
        }
    }
}
