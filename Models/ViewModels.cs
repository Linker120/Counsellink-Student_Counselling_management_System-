using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace CounselLinkWeb.Models
{
    

    
    public class DashboardViewModel
    {
        public int TotalStudents { get; set; }
        public int ActiveStudents { get; set; }
        public int ActiveCounsellors { get; set; }
        public int TotalAppointments { get; set; }
        public int PendingAppointments { get; set; }
        public int TodayAppointments { get; set; }
        public int ConfirmedAppointments { get; set; }   
        public int NotesToWrite { get; set; }            
        public List<Appointment> UpcomingAppointments { get; set; } = new List<Appointment>();
        public List<Appointment> ReminderAppointments { get; set; } = new List<Appointment>();
    }

    
    public class StudentDetailsViewModel
    {
        public Student Student { get; set; } = new Student();
        public List<Appointment> Appointments { get; set; } = new List<Appointment>();
    }

    
    public class CounsellorDetailsViewModel
    {
        public Counsellor Counsellor { get; set; } = new Counsellor();
        public List<Appointment> Appointments { get; set; } = new List<Appointment>();
    }

    public class StudentRegistrationViewModel
    {
        [Required(ErrorMessage = "Username is required.")]
        [StringLength(50, MinimumLength = 3, ErrorMessage = "Username must be between 3 and 50 characters.")]
        public string Username { get; set; }

        [Required(ErrorMessage = "Password is required.")]
        [StringLength(100, MinimumLength = 6, ErrorMessage = "Password must be at least 6 characters.")]
        [DataType(DataType.Password)]
        public string Password { get; set; }

        [Required(ErrorMessage = "Please confirm the password.")]
        [Compare("Password", ErrorMessage = "The two passwords do not match.")]
        [DataType(DataType.Password)]
        [Display(Name = "Confirm Password")]
        public string ConfirmPassword { get; set; }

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
        [EmailAddress(ErrorMessage = "Please enter a valid email address.")]
        public string Email { get; set; }

        [Required(ErrorMessage = "Phone Number is required.")]
        [RegularExpression(@"^(07[2389][0-9]{7}|\+?2507[2389][0-9]{7})$", ErrorMessage = "Enter a Rwanda phone number starting with 078, 079, 073 or 072, optionally with the +250 country code.")]
        [Display(Name = "Phone Number")]
        public string PhoneNumber { get; set; }

        [Required(ErrorMessage = "Please select a Faculty.")]
        [StringLength(100)]
        public string Faculty { get; set; }

        [Required(ErrorMessage = "Please select an Academic Year.")]
        [Range(2000, 2100, ErrorMessage = "Please select a valid Academic Year.")]
        [Display(Name = "Academic Year")]
        public int? AcademicYear { get; set; }
    }
}
