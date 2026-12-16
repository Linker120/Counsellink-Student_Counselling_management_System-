using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using MySql.Data.MySqlClient;
using CounselLinkWeb.Data;
using CounselLinkWeb.Models;

namespace CounselLinkWeb.Controllers
{
    
    
    
    [Authorize(Roles = "Administrator,Counsellor")]
    public class StudentsController : Controller
    {
        private readonly DbConnectionFactory _connectionFactory;
        private readonly AuditLogger _auditLogger;

        public StudentsController(DbConnectionFactory connectionFactory, AuditLogger auditLogger)
        {
            _connectionFactory = connectionFactory;
            _auditLogger = auditLogger;
        }

        
        
        public async Task<IActionResult> Index(string search)
        {
            var students = new List<Student>();

            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();

            string query = "SELECT * FROM students";

            
            if (!string.IsNullOrEmpty(search))
            {
                query += @" WHERE registration_number LIKE @search
                               OR first_name LIKE @search
                               OR last_name LIKE @search
                               OR email LIKE @search
                               OR faculty LIKE @search";
            }
            query += " ORDER BY first_name, last_name";

            using var command = new MySqlCommand(query, connection);
            command.Parameters.AddWithValue("@search", "%" + search + "%");

            using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                students.Add(ReadStudent(reader));
            }

            ViewData["Search"] = search;
            return View(students);
        }

        
        
        public async Task<IActionResult> Details(int id)
        {
            Student student = await GetStudentById(id);
            if (student == null)
            {
                return NotFound();
            }

            var model = new StudentDetailsViewModel();
            model.Student = student;

            
            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();

            string query = @"SELECT a.appointment_id, a.counsellor_id, a.appointment_date, a.appointment_time,
                                    IFNULL(a.status, 'Pending') AS status,
                                    CONCAT(c.first_name, ' ', c.last_name) AS counsellor_name
                             FROM appointments a
                             JOIN counsellors c ON a.counsellor_id = c.counsellor_id
                             WHERE a.student_id = @id
                             ORDER BY a.appointment_date DESC, a.appointment_time DESC";

            using var command = new MySqlCommand(query, connection);
            command.Parameters.AddWithValue("@id", id);

            using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                model.Appointments.Add(new Appointment
                {
                    AppointmentId = reader.GetInt32("appointment_id"),
                    CounsellorId = reader.GetInt32("counsellor_id"),
                    AppointmentDate = reader.GetDateTime("appointment_date"),
                    AppointmentTime = (TimeSpan)reader["appointment_time"],
                    Status = reader.GetString("status"),
                    CounsellorName = reader.GetString("counsellor_name")
                });
            }

            return View(model);
        }

        
        
        [HttpGet]
        [Authorize(Roles = "Administrator")]
        public async Task<IActionResult> Create()
        {
            await LoadAccounts(0);
            return View(new Student());
        }

        
        [HttpPost]
        [Authorize(Roles = "Administrator")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Student student)
        {
            
            if (student.DateOfBirth != null && student.DateOfBirth >= DateTime.Today)
            {
                ModelState.AddModelError("DateOfBirth", "Date of Birth must be in the past.");
            }

            
            if (!ModelState.IsValid)
            {
                await LoadAccounts(0);
                return View(student);
            }

            try
            {
                using var connection = _connectionFactory.CreateConnection();
                await connection.OpenAsync();

                string query = @"INSERT INTO students
                                    (user_id, registration_number, first_name, last_name, gender, date_of_birth,
                                     email, phone_number, faculty, academic_year, is_active)
                                 VALUES
                                    (@userId, @reg, @firstName, @lastName, @gender, @dob,
                                     @email, @phone, @faculty, @year, @active)";

                using var command = new MySqlCommand(query, connection);
                AddStudentParameters(command, student);

                await command.ExecuteNonQueryAsync();
                int studentId = Convert.ToInt32(await new MySqlCommand("SELECT LAST_INSERT_ID()", connection).ExecuteScalarAsync());
                await _auditLogger.LogAsync(connection, _auditLogger.CurrentUserId(User), "Created student #" + studentId);

                TempData["Success"] = "Student " + student.FullName + " was registered successfully.";
                return RedirectToAction("Index");
            }
            catch (MySqlException ex)
            {
                
                if (ex.Number == 1062)
                {
                    ModelState.AddModelError("RegistrationNumber",
                        "Registration Number '" + student.RegistrationNumber + "' already exists.");
                }
                else
                {
                    ModelState.AddModelError("", "Database error: " + ex.Message);
                }
                await LoadAccounts(0);
                return View(student);
            }
        }

        
        
        [HttpGet]
        [Authorize(Roles = "Administrator")]
        public async Task<IActionResult> Edit(int id)
        {
            Student student = await GetStudentById(id);
            if (student == null)
            {
                return NotFound();
            }
            await LoadAccounts(id);
            return View(student);
        }

        
        [HttpPost]
        [Authorize(Roles = "Administrator")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, Student student)
        {
            if (student.DateOfBirth != null && student.DateOfBirth >= DateTime.Today)
            {
                ModelState.AddModelError("DateOfBirth", "Date of Birth must be in the past.");
            }

            if (!ModelState.IsValid)
            {
                await LoadAccounts(id);
                return View(student);
            }

            try
            {
                using var connection = _connectionFactory.CreateConnection();
                await connection.OpenAsync();

                string query = @"UPDATE students SET
                                    user_id = @userId,
                                    registration_number = @reg,
                                    first_name = @firstName,
                                    last_name = @lastName,
                                    gender = @gender,
                                    date_of_birth = @dob,
                                    email = @email,
                                    phone_number = @phone,
                                    faculty = @faculty,
                                    academic_year = @year,
                                    is_active = @active
                                 WHERE student_id = @id";

                using var command = new MySqlCommand(query, connection);
                AddStudentParameters(command, student);
                command.Parameters.AddWithValue("@id", id);

                await command.ExecuteNonQueryAsync();
                await _auditLogger.LogAsync(connection, _auditLogger.CurrentUserId(User), "Edited student #" + id);

                TempData["Success"] = "Student " + student.FullName + " was updated successfully.";
                return RedirectToAction("Index");
            }
            catch (MySqlException ex)
            {
                if (ex.Number == 1062)
                {
                    ModelState.AddModelError("RegistrationNumber",
                        "Registration Number '" + student.RegistrationNumber + "' already exists.");
                }
                else
                {
                    ModelState.AddModelError("", "Database error: " + ex.Message);
                }
                await LoadAccounts(id);
                return View(student);
            }
        }

        
        
        [HttpGet]
        [Authorize(Roles = "Administrator")]
        public async Task<IActionResult> Delete(int id)
        {
            Student student = await GetStudentById(id);
            if (student == null)
            {
                return NotFound();
            }

            ViewData["AppointmentCount"] = await CountAppointments(id);
            return View(student);
        }

        
        [HttpPost, ActionName("Delete")]
        [Authorize(Roles = "Administrator")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            
            int appointmentCount = await CountAppointments(id);
            if (appointmentCount > 0)
            {
                TempData["Error"] = "This student cannot be deleted because they have " + appointmentCount +
                                    " appointment(s). Delete the appointments first.";
                return RedirectToAction("Details", new { id = id });
            }

            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();

            using var command = new MySqlCommand("DELETE FROM students WHERE student_id = @id", connection);
            command.Parameters.AddWithValue("@id", id);
            await command.ExecuteNonQueryAsync();
            await _auditLogger.LogAsync(connection, _auditLogger.CurrentUserId(User), "Deleted student #" + id);

            TempData["Success"] = "The student was deleted.";
            return RedirectToAction("Index");
        }

        

        
        private async Task<Student> GetStudentById(int id)
        {
            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();

            using var command = new MySqlCommand("SELECT * FROM students WHERE student_id = @id", connection);
            command.Parameters.AddWithValue("@id", id);

            using var reader = await command.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                return ReadStudent(reader);
            }
            return null;
        }

        
        
        private async Task LoadAccounts(int studentId)
        {
            var accounts = new List<SelectListItem>();

            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();

            string query = @"SELECT u.user_id, u.username FROM app_users u
                             WHERE u.role = 'Student'
                               AND u.user_id NOT IN (SELECT user_id FROM students
                                                     WHERE user_id IS NOT NULL AND student_id <> @id)
                             ORDER BY u.username";

            using var command = new MySqlCommand(query, connection);
            command.Parameters.AddWithValue("@id", studentId);
            using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                accounts.Add(new SelectListItem(reader.GetString("username"), reader.GetInt32("user_id").ToString()));
            }

            ViewBag.Accounts = accounts;
        }

        
        private async Task<int> CountAppointments(int studentId)
        {
            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();

            using var command = new MySqlCommand("SELECT COUNT(*) FROM appointments WHERE student_id = @id", connection);
            command.Parameters.AddWithValue("@id", studentId);

            return Convert.ToInt32(await command.ExecuteScalarAsync());
        }

        
        private Student ReadStudent(DbDataReader reader)
        {
            var student = new Student();
            student.StudentId = reader.GetInt32("student_id");

            
            if (reader["user_id"] != DBNull.Value)
            {
                student.UserId = reader.GetInt32("user_id");
            }
            student.RegistrationNumber = reader.GetString("registration_number");
            student.FirstName = reader.GetString("first_name");
            student.LastName = reader.GetString("last_name");
            student.Gender = reader.GetString("gender");
            student.Email = reader.GetString("email");
            student.PhoneNumber = reader.GetString("phone_number");
            student.Faculty = reader.GetString("faculty");
            student.AcademicYear = reader.GetInt32("academic_year");

            
            if (reader["date_of_birth"] != DBNull.Value)
            {
                student.DateOfBirth = reader.GetDateTime("date_of_birth");
            }

            
            student.IsActive = reader["is_active"] == DBNull.Value || reader.GetBoolean("is_active");

            return student;
        }

        
        private void AddStudentParameters(MySqlCommand command, Student student)
        {
            command.Parameters.AddWithValue("@userId", student.UserId);
            command.Parameters.AddWithValue("@reg", student.RegistrationNumber);
            command.Parameters.AddWithValue("@firstName", student.FirstName);
            command.Parameters.AddWithValue("@lastName", student.LastName);
            command.Parameters.AddWithValue("@gender", student.Gender);
            command.Parameters.AddWithValue("@dob", student.DateOfBirth);
            command.Parameters.AddWithValue("@email", student.Email);
            command.Parameters.AddWithValue("@phone", student.PhoneNumber);
            command.Parameters.AddWithValue("@faculty", student.Faculty);
            command.Parameters.AddWithValue("@year", student.AcademicYear);
            command.Parameters.AddWithValue("@active", student.IsActive);
        }
    }
}
