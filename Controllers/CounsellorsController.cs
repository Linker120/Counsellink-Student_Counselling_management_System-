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
    
    
    [Authorize(Roles = "Administrator")]
    public class CounsellorsController : Controller
    {
        private readonly DbConnectionFactory _connectionFactory;
        private readonly AuditLogger _auditLogger;

        
        private const string SelectCounsellors = @"
            SELECT c.counsellor_id, c.user_id, u.username, c.employee_number, c.first_name, c.last_name, c.gender,
                   c.email, c.phone_number, c.specialization,
                   IFNULL(c.qualification, '') AS qualification,
                   IFNULL(c.office_location, '') AS office_location,
                   IFNULL(c.availability_status, 1) AS availability_status,
                   COALESCE((SELECT GROUP_CONCAT(CONCAT(ca.day_of_week, ' ', TIME_FORMAT(ca.start_time, '%H:%i'), '-', TIME_FORMAT(ca.end_time, '%H:%i'))
                             ORDER BY FIELD(ca.day_of_week, 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday'), ca.start_time SEPARATOR ', ')
                             FROM counsellor_availability ca WHERE ca.counsellor_id = c.counsellor_id),
                            'Monday-Friday 08:00-17:00') AS working_hours,
                   (SELECT COUNT(*) FROM appointments a WHERE a.counsellor_id = c.counsellor_id) AS appointment_count
            FROM counsellors c
            JOIN app_users u ON c.user_id = u.user_id";

        public CounsellorsController(DbConnectionFactory connectionFactory, AuditLogger auditLogger)
        {
            _connectionFactory = connectionFactory;
            _auditLogger = auditLogger;
        }

        
        
        public async Task<IActionResult> Index()
        {
            var counsellors = new List<Counsellor>();

            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();

            using var command = new MySqlCommand(SelectCounsellors + " ORDER BY c.first_name, c.last_name", connection);
            using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                counsellors.Add(ReadCounsellor(reader));
            }

            return View(counsellors);
        }

        
        public async Task<IActionResult> Details(int id)
        {
            Counsellor counsellor = await GetCounsellorById(id);
            if (counsellor == null)
            {
                return NotFound();
            }

            var model = new CounsellorDetailsViewModel();
            model.Counsellor = counsellor;

            
            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();

            string query = @"SELECT a.appointment_id, a.appointment_date, a.appointment_time,
                                    IFNULL(a.status, 'Pending') AS status,
                                    CONCAT(s.first_name, ' ', s.last_name) AS student_name
                             FROM appointments a
                             JOIN students s ON a.student_id = s.student_id
                             WHERE a.counsellor_id = @id
                             ORDER BY a.appointment_date DESC, a.appointment_time DESC";

            using var command = new MySqlCommand(query, connection);
            command.Parameters.AddWithValue("@id", id);
            using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                model.Appointments.Add(new Appointment
                {
                    AppointmentId = reader.GetInt32("appointment_id"),
                    AppointmentDate = reader.GetDateTime("appointment_date"),
                    AppointmentTime = (TimeSpan)reader["appointment_time"],
                    Status = reader.GetString("status"),
                    StudentName = reader.GetString("student_name")
                });
            }

            return View(model);
        }

        
        [HttpGet]
        [Authorize(Roles = "Administrator")]
        public async Task<IActionResult> Create()
        {
            await LoadAccounts(0);
            return View(new Counsellor());
        }

        [HttpPost]
        [Authorize(Roles = "Administrator")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Counsellor counsellor)
        {
            if (counsellor.UserId == null || counsellor.UserId == 0)
            {
                if (string.IsNullOrWhiteSpace(counsellor.NewUsername))
                    ModelState.AddModelError("NewUsername", "Enter a username or select an available login account.");
                if (string.IsNullOrWhiteSpace(counsellor.NewPassword) || counsellor.NewPassword.Length < 6)
                    ModelState.AddModelError("NewPassword", "The password must be at least 6 characters.");
            }

            if (!ModelState.IsValid)
            {
                await LoadAccounts(0);
                return View(counsellor);
            }

            try
            {
                using var connection = _connectionFactory.CreateConnection();
                await connection.OpenAsync();
                using var transaction = await connection.BeginTransactionAsync();

                if (counsellor.UserId == null || counsellor.UserId == 0)
                {
                    PasswordHasher.CreateHash(counsellor.NewPassword, out string hash, out string salt);
                    using var accountCommand = new MySqlCommand(
                        "INSERT INTO app_users (username, password_hash, password_salt, role, is_active) " +
                        "VALUES (@username, @hash, @salt, 'Counsellor', 1); SELECT LAST_INSERT_ID();",
                        connection, (MySqlTransaction)transaction);
                    accountCommand.Parameters.AddWithValue("@username", counsellor.NewUsername);
                    accountCommand.Parameters.AddWithValue("@hash", hash);
                    accountCommand.Parameters.AddWithValue("@salt", salt);
                    counsellor.UserId = Convert.ToInt32(await accountCommand.ExecuteScalarAsync());
                }

                string query = @"INSERT INTO counsellors
                                    (user_id, employee_number, first_name, last_name, gender, email, phone_number,
                                     qualification, specialization, office_location, availability_status)
                                 VALUES
                                    (@userId, @employeeNumber, @firstName, @lastName, @gender, @email, @phone,
                                     @qualification, @specialization, @office, 1)";

                using var command = new MySqlCommand(query, connection, (MySqlTransaction)transaction);
                AddCounsellorParameters(command, counsellor);
                await command.ExecuteNonQueryAsync();
                int counsellorId = Convert.ToInt32(await new MySqlCommand("SELECT LAST_INSERT_ID()", connection, (MySqlTransaction)transaction).ExecuteScalarAsync());
                await transaction.CommitAsync();
                await _auditLogger.LogAsync(connection, _auditLogger.CurrentUserId(User), "Created counsellor #" + counsellorId);

                TempData["Success"] = "Counsellor " + counsellor.FullName + " was added with login account. " +
                                      (string.IsNullOrEmpty(counsellor.NewUsername) ? "" : "Username: " + counsellor.NewUsername);
                return RedirectToAction("Index");
            }
            catch (MySqlException ex) when (ex.Number == 1062)
            {
                
                ModelState.AddModelError("", "This Employee Number or Login Account is already used by another counsellor.");
                await LoadAccounts(0);
                return View(counsellor);
            }
        }

        
        [HttpGet]
        [Authorize(Roles = "Administrator")]
        public async Task<IActionResult> Edit(int id)
        {
            Counsellor counsellor = await GetCounsellorById(id);
            if (counsellor == null)
            {
                return NotFound();
            }

            await LoadAccounts(id);
            return View(counsellor);
        }

        [HttpPost]
        [Authorize(Roles = "Administrator")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, Counsellor counsellor)
        {
            counsellor.CounsellorId = id;
            if (counsellor.UserId == null || counsellor.UserId == 0)
            {
                ModelState.AddModelError("UserId", "Please select a login account for this counsellor.");
            }

            if (!ModelState.IsValid)
            {
                await LoadAccounts(id);
                return View(counsellor);
            }

            try
            {
                using var connection = _connectionFactory.CreateConnection();
                await connection.OpenAsync();

                string query = @"UPDATE counsellors SET
                                    user_id = @userId,
                                    employee_number = @employeeNumber,
                                    first_name = @firstName,
                                    last_name = @lastName,
                                    gender = @gender,
                                    email = @email,
                                    phone_number = @phone,
                                    qualification = @qualification,
                                    specialization = @specialization,
                                    office_location = @office
                                 WHERE counsellor_id = @id";

                using var command = new MySqlCommand(query, connection);
                AddCounsellorParameters(command, counsellor);
                command.Parameters.AddWithValue("@id", id);
                if (await command.ExecuteNonQueryAsync() == 0)
                {
                    return NotFound();
                }

                await _auditLogger.LogAsync(connection, _auditLogger.CurrentUserId(User), "Edited counsellor #" + id);
                TempData["Success"] = "Counsellor " + counsellor.FullName + " was updated.";
                return RedirectToAction("Index");
            }
            catch (MySqlException ex) when (ex.Number == 1062)
            {
                ModelState.AddModelError("", "This Employee Number or Login Account is already used by another counsellor.");
                await LoadAccounts(id);
                return View(counsellor);
            }
        }

        
        
        
        [HttpPost]
        [Authorize(Roles = "Administrator")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleActive(int id)
        {
            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();

            using var command = new MySqlCommand(
                "UPDATE counsellors SET availability_status = NOT IFNULL(availability_status, 1) WHERE counsellor_id = @id", connection);
            command.Parameters.AddWithValue("@id", id);
            await command.ExecuteNonQueryAsync();
            await _auditLogger.LogAsync(connection, _auditLogger.CurrentUserId(User), "Changed status for counsellor #" + id);

            TempData["Success"] = "The counsellor's status was changed.";
            return RedirectToAction("Index");
        }

        

        private async Task<Counsellor> GetCounsellorById(int id)
        {
            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();

            using var command = new MySqlCommand(SelectCounsellors + " WHERE c.counsellor_id = @id", connection);
            command.Parameters.AddWithValue("@id", id);
            using var reader = await command.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                return ReadCounsellor(reader);
            }
            return null;
        }

        
        
        private async Task LoadAccounts(int counsellorId)
        {
            var accounts = new List<SelectListItem>();

            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();

            string query = @"SELECT u.user_id, u.username FROM app_users u
                             WHERE u.role = 'Counsellor'
                                               AND (u.is_active = 1 OR u.user_id IN (SELECT user_id FROM counsellors WHERE counsellor_id = @id))
                                               AND u.user_id NOT IN (SELECT user_id FROM counsellors WHERE counsellor_id <> @id)
                                              ORDER BY u.username";

            using var command = new MySqlCommand(query, connection);
            command.Parameters.AddWithValue("@id", counsellorId);
            using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                accounts.Add(new SelectListItem(reader.GetString("username"), reader.GetInt32("user_id").ToString()));
            }

            ViewBag.Accounts = accounts;
            ViewBag.AccountCount = accounts.Count;
        }

        private void AddCounsellorParameters(MySqlCommand command, Counsellor counsellor)
        {
            command.Parameters.AddWithValue("@userId", counsellor.UserId);
            command.Parameters.AddWithValue("@employeeNumber", counsellor.EmployeeNumber);
            command.Parameters.AddWithValue("@firstName", counsellor.FirstName);
            command.Parameters.AddWithValue("@lastName", counsellor.LastName);
            command.Parameters.AddWithValue("@gender", counsellor.Gender);
            command.Parameters.AddWithValue("@email", counsellor.Email);
            command.Parameters.AddWithValue("@phone", counsellor.PhoneNumber);
            command.Parameters.AddWithValue("@qualification", counsellor.Qualification ?? "");
            command.Parameters.AddWithValue("@specialization", counsellor.Specialization);
            command.Parameters.AddWithValue("@office", counsellor.OfficeLocation ?? "");
        }

        
        private Counsellor ReadCounsellor(DbDataReader reader)
        {
            var counsellor = new Counsellor();
            counsellor.CounsellorId = reader.GetInt32("counsellor_id");
            counsellor.UserId = reader.GetInt32("user_id");
            counsellor.Username = reader.GetString("username");
            counsellor.EmployeeNumber = reader.GetString("employee_number");
            counsellor.FirstName = reader.GetString("first_name");
            counsellor.LastName = reader.GetString("last_name");
            counsellor.Gender = reader.GetString("gender");
            counsellor.Email = reader.GetString("email");
            counsellor.PhoneNumber = reader.GetString("phone_number");
            counsellor.Specialization = reader.GetString("specialization");
            counsellor.Qualification = reader.GetString("qualification");
            counsellor.OfficeLocation = reader.GetString("office_location");
            counsellor.IsActive = reader.GetBoolean("availability_status");
            counsellor.WorkingHours = reader.GetString("working_hours");
            counsellor.AppointmentCount = reader.GetInt32("appointment_count");
            return counsellor;
        }
    }
}
