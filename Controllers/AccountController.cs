using System;
using System.Collections.Generic;
using System.Data;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MySql.Data.MySqlClient;
using CounselLinkWeb.Data;
using CounselLinkWeb.Models;

namespace CounselLinkWeb.Controllers
{
    
    public class AccountController : Controller
    {
        private readonly DbConnectionFactory _connectionFactory;
        private readonly AuditLogger _auditLogger;

        public AccountController(DbConnectionFactory connectionFactory, AuditLogger auditLogger)
        {
            _connectionFactory = connectionFactory;
            _auditLogger = auditLogger;
        }

        
        
        [HttpGet]
        [AllowAnonymous]
        public IActionResult Login()
        {
            return View(new LoginViewModel());
        }

        
        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(LoginViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();

            
            int userId = 0;
            string role = "", hash = "", salt = "";
            bool isActive = false;
            int failedAttempts = 0;
            DateTime? lockedUntil = null;

            using (var command = new MySqlCommand(
                "SELECT user_id, role, password_hash, password_salt, is_active, failed_attempts, locked_until " +
                "FROM app_users WHERE username = @username", connection))
            {
                command.Parameters.AddWithValue("@username", model.Username);
                using var reader = await command.ExecuteReaderAsync();
                if (await reader.ReadAsync())
                {
                    userId = reader.GetInt32("user_id");
                    role = reader.GetString("role");
                    hash = reader.GetString("password_hash");
                    salt = reader.GetString("password_salt");
                    isActive = reader.GetBoolean("is_active");
                    failedAttempts = reader.GetInt32("failed_attempts");
                    if (reader["locked_until"] != DBNull.Value)
                    {
                        lockedUntil = reader.GetDateTime("locked_until");
                    }
                }
            }

            
            string wrongLogin = "Wrong username or password.";

            if (userId == 0)
            {
                ModelState.AddModelError("", wrongLogin);
                return View(model);
            }

            
            if (!isActive)
            {
                ModelState.AddModelError("", "This account is deactivated. Please contact the administrator.");
                return View(model);
            }

            
            if (lockedUntil != null && lockedUntil > DateTime.Now)
            {
                ModelState.AddModelError("", "Too many wrong attempts. Try again after " + lockedUntil.Value.ToString("HH:mm") + ".");
                return View(model);
            }

            
            if (!PasswordHasher.Verify(model.Password, hash, salt))
            {
                failedAttempts++;
                DateTime? lockTime = null;
                if (failedAttempts >= 3)
                {
                    lockTime = DateTime.Now.AddMinutes(5);
                    failedAttempts = 0;
                }

                using var update = new MySqlCommand(
                    "UPDATE app_users SET failed_attempts = @attempts, locked_until = @locked WHERE user_id = @id", connection);
                update.Parameters.AddWithValue("@attempts", failedAttempts);
                update.Parameters.AddWithValue("@locked", lockTime);
                update.Parameters.AddWithValue("@id", userId);
                await update.ExecuteNonQueryAsync();

                ModelState.AddModelError("", lockTime == null ? wrongLogin
                    : "Too many wrong attempts. Login is locked for 5 minutes.");
                return View(model);
            }

            
            using (var update = new MySqlCommand(
                "UPDATE app_users SET failed_attempts = 0, locked_until = NULL, last_login = NOW() WHERE user_id = @id", connection))
            {
                update.Parameters.AddWithValue("@id", userId);
                await update.ExecuteNonQueryAsync();
            }

            
            int studentId = await FindLinkedId(connection, "SELECT student_id FROM students WHERE user_id = @id", userId);
            int counsellorId = await FindLinkedId(connection, "SELECT counsellor_id FROM counsellors WHERE user_id = @id", userId);

            
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.Name, model.Username),
                new Claim(ClaimTypes.Role, role),
                new Claim("UserId", userId.ToString()),
                new Claim("StudentId", studentId.ToString()),
                new Claim("CounsellorId", counsellorId.ToString())
            };
            var identity = new ClaimsIdentity(claims, "Cookies");
            await HttpContext.SignInAsync("Cookies", new ClaimsPrincipal(identity));

            await WriteAudit(connection, userId, "Logged in to the web application");

            TempData["Success"] = "Welcome, " + model.Username + "! You are logged in as " + role + ".";
            return RedirectToAction("Index", "Home");
        }

        
        [HttpGet]
        [AllowAnonymous]
        public IActionResult Register()
        {
            if (User.Identity?.IsAuthenticated == true)
            {
                return RedirectToAction("Index", "Home");
            }
            return View(new StudentRegistrationViewModel());
        }

        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Register(StudentRegistrationViewModel model)
        {
            if (model.DateOfBirth != null && model.DateOfBirth >= DateTime.Today)
            {
                ModelState.AddModelError("DateOfBirth", "Date of Birth must be in the past.");
            }

            if (!ModelState.IsValid)
            {
                return View(model);

            }

            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();

            using (var usernameCommand = new MySqlCommand(
                "SELECT COUNT(*) FROM app_users WHERE username = @username", connection))
            {
                usernameCommand.Parameters.AddWithValue("@username", model.Username);
                if (Convert.ToInt32(await usernameCommand.ExecuteScalarAsync()) > 0)
                {
                    ModelState.AddModelError("Username", "This username is already in use.");
                    return View(model);
                }
            }

            using (var registrationCommand = new MySqlCommand(
                "SELECT COUNT(*) FROM students WHERE registration_number = @registrationNumber", connection))
            {
                registrationCommand.Parameters.AddWithValue("@registrationNumber", model.RegistrationNumber);
                if (Convert.ToInt32(await registrationCommand.ExecuteScalarAsync()) > 0)
                {
                    ModelState.AddModelError("RegistrationNumber", "This registration number is already in use.");
                    return View(model);
                }
            }

            PasswordHasher.CreateHash(model.Password, out string hash, out string salt);
            using var transaction = await connection.BeginTransactionAsync();

            try
            {
                using (var accountCommand = new MySqlCommand(
                    "INSERT INTO app_users (username, password_hash, password_salt, role, is_active) " +
                    "VALUES (@username, @hash, @salt, 'Student', 1); SELECT LAST_INSERT_ID();", connection, (MySqlTransaction)transaction))
                {
                    accountCommand.Parameters.AddWithValue("@username", model.Username);
                    accountCommand.Parameters.AddWithValue("@hash", hash);
                    accountCommand.Parameters.AddWithValue("@salt", salt);
                    int userId = Convert.ToInt32(await accountCommand.ExecuteScalarAsync());

                    using var studentCommand = new MySqlCommand(
                        "INSERT INTO students " +
                        "(user_id, registration_number, first_name, last_name, gender, date_of_birth, email, phone_number, faculty, academic_year, is_active) " +
                        "VALUES (@userId, @registrationNumber, @firstName, @lastName, @gender, @dateOfBirth, @email, @phoneNumber, @faculty, @academicYear, 1)",
                        connection, (MySqlTransaction)transaction);
                    studentCommand.Parameters.AddWithValue("@userId", userId);
                    studentCommand.Parameters.AddWithValue("@registrationNumber", model.RegistrationNumber);
                    studentCommand.Parameters.AddWithValue("@firstName", model.FirstName);
                    studentCommand.Parameters.AddWithValue("@lastName", model.LastName);
                    studentCommand.Parameters.AddWithValue("@gender", model.Gender);
                    studentCommand.Parameters.AddWithValue("@dateOfBirth", model.DateOfBirth);
                    studentCommand.Parameters.AddWithValue("@email", model.Email);
                    studentCommand.Parameters.AddWithValue("@phoneNumber", model.PhoneNumber);
                    studentCommand.Parameters.AddWithValue("@faculty", model.Faculty);
                    studentCommand.Parameters.AddWithValue("@academicYear", model.AcademicYear);
                    await studentCommand.ExecuteNonQueryAsync();
                    int studentId = Convert.ToInt32(await new MySqlCommand("SELECT LAST_INSERT_ID()", connection, (MySqlTransaction)transaction).ExecuteScalarAsync());
                    await _auditLogger.LogAsync(connection, userId, "Created student #" + studentId);
                }

                await transaction.CommitAsync();
                TempData["Success"] = "Your student account was created. You can now log in.";
                return RedirectToAction("Login");
            }
            catch (MySqlException ex) when (ex.Number == 1062)
            {
                await transaction.RollbackAsync();
                ModelState.AddModelError("", "The username or registration number is already in use.");
                return View(model);
            }
        }

        
        
        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();
            await WriteAudit(connection, int.Parse(User.FindFirst("UserId").Value), "Logged out of the web application");

            await HttpContext.SignOutAsync("Cookies");
            TempData["Success"] = "You have logged out.";
            return RedirectToAction("Login");
        }

        
        
        [HttpGet]
        [Authorize]
        public IActionResult ChangePassword()
        {
            return View(new ChangePasswordViewModel());
        }

        
        [HttpGet]
        [Authorize(Roles = "Student")]
        public async Task<IActionResult> Profile()
        {
            int studentId = Convert.ToInt32(User.FindFirst("StudentId")?.Value);
            if (studentId <= 0)
            {
                TempData["Error"] = "Your login is not linked to a student record. Please contact the administrator.";
                return RedirectToAction("Index", "Home");
            }

            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();
            using var command = new MySqlCommand(
                "SELECT student_id, registration_number, first_name, last_name, email, phone_number, faculty, academic_year " +
                "FROM students WHERE student_id = @studentId", connection);
            command.Parameters.AddWithValue("@studentId", studentId);
            using var reader = await command.ExecuteReaderAsync();
            if (!await reader.ReadAsync())
            {
                return NotFound();
            }

            var student = new Student
            {
                StudentId = Convert.ToInt32(reader["student_id"]),
                RegistrationNumber = Convert.ToString(reader["registration_number"]),
                FirstName = Convert.ToString(reader["first_name"]),
                LastName = Convert.ToString(reader["last_name"]),
                Email = Convert.ToString(reader["email"]),
                PhoneNumber = Convert.ToString(reader["phone_number"]),
                Faculty = Convert.ToString(reader["faculty"]),
                AcademicYear = Convert.ToInt32(reader["academic_year"])
            };
            return View(student);
        }

        [HttpPost]
        [Authorize(Roles = "Student")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Profile(Student student)
        {
            int studentId = Convert.ToInt32(User.FindFirst("StudentId")?.Value);
            if (studentId <= 0)
            {
                TempData["Error"] = "Your login is not linked to a student record. Please contact the administrator.";
                return RedirectToAction("Index", "Home");
            }

            student.StudentId = studentId;

            foreach (string field in new[]
            {
                nameof(Student.RegistrationNumber), nameof(Student.FirstName), nameof(Student.LastName),
                nameof(Student.Gender), nameof(Student.DateOfBirth), nameof(Student.Faculty),
                nameof(Student.AcademicYear), nameof(Student.UserId), nameof(Student.IsActive)
            })
            {
                ModelState.Remove(field);
            }

            if (string.IsNullOrWhiteSpace(student.Email) ||
                !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(student.Email))
            {
                ModelState.AddModelError(nameof(Student.Email), "Please enter a valid email address, e.g. name@example.com.");
            }
            if (string.IsNullOrWhiteSpace(student.PhoneNumber) ||
                !System.Text.RegularExpressions.Regex.IsMatch(student.PhoneNumber,
                    @"^(07[2389][0-9]{7}|\+?2507[2389][0-9]{7})$"))
            {
                ModelState.AddModelError(nameof(Student.PhoneNumber),
                    "Enter a Rwanda phone number starting with 078, 079, 073 or 072, optionally with the +250 country code.");
            }

            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();

            if (!ModelState.IsValid)
            {
                await LoadProfileStudent(connection, studentId, student);
                return View(student);
            }

            using var command = new MySqlCommand(
                "UPDATE students SET email = @email, phone_number = @phone WHERE student_id = @studentId", connection);
            command.Parameters.AddWithValue("@email", student.Email.Trim());
            command.Parameters.AddWithValue("@phone", student.PhoneNumber.Trim());
            command.Parameters.AddWithValue("@studentId", studentId);
            await command.ExecuteNonQueryAsync();
            await _auditLogger.LogAsync(connection, _auditLogger.CurrentUserId(User), "Edited student #" + studentId);

            TempData["Success"] = "Your profile was updated.";
            return RedirectToAction("Profile");
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            int userId = int.Parse(User.FindFirst("UserId").Value);

            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();

            
            string hash = "", salt = "";
            using (var command = new MySqlCommand("SELECT password_hash, password_salt FROM app_users WHERE user_id = @id", connection))
            {
                command.Parameters.AddWithValue("@id", userId);
                using var reader = await command.ExecuteReaderAsync();
                if (await reader.ReadAsync())
                {
                    hash = reader.GetString("password_hash");
                    salt = reader.GetString("password_salt");
                }
            }

            if (!PasswordHasher.Verify(model.CurrentPassword, hash, salt))
            {
                ModelState.AddModelError("CurrentPassword", "The current password is wrong.");
                return View(model);
            }

            PasswordHasher.CreateHash(model.NewPassword, out string newHash, out string newSalt);

            using (var update = new MySqlCommand(
                "UPDATE app_users SET password_hash = @hash, password_salt = @salt WHERE user_id = @id", connection))
            {
                update.Parameters.AddWithValue("@hash", newHash);
                update.Parameters.AddWithValue("@salt", newSalt);
                update.Parameters.AddWithValue("@id", userId);
                await update.ExecuteNonQueryAsync();
            }

            await _auditLogger.LogAsync(connection, userId, "Changed password for user #" + userId);
            TempData["Success"] = "Your password was changed.";
            return RedirectToAction("Index", "Home");
        }

        
        [AllowAnonymous]
        public IActionResult AccessDenied()
        {
            return View();
        }



        private async Task LoadProfileStudent(MySqlConnection connection, int studentId, Student student)
        {
            using var command = new MySqlCommand(
                "SELECT registration_number, first_name, last_name, faculty, academic_year " +
                "FROM students WHERE student_id = @studentId", connection);
            command.Parameters.AddWithValue("@studentId", studentId);
            using var reader = await command.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                student.RegistrationNumber = Convert.ToString(reader["registration_number"]);
                student.FirstName = Convert.ToString(reader["first_name"]);
                student.LastName = Convert.ToString(reader["last_name"]);
                student.Faculty = Convert.ToString(reader["faculty"]);
                student.AcademicYear = Convert.ToInt32(reader["academic_year"]);
            }
        }


        private async Task<int> FindLinkedId(MySqlConnection connection, string query, int userId)
        {
            using var command = new MySqlCommand(query, connection);
            command.Parameters.AddWithValue("@id", userId);
            object result = await command.ExecuteScalarAsync();
            return result == null ? 0 : Convert.ToInt32(result);
        }

        
        private async Task WriteAudit(MySqlConnection connection, int userId, string action)
        {
            using var command = new MySqlCommand(
                "INSERT INTO audit_logs (user_id, action_performed) VALUES (@id, @action)", connection);
            command.Parameters.AddWithValue("@id", userId);
            command.Parameters.AddWithValue("@action", action);
            await command.ExecuteNonQueryAsync();
        }
    }
}
