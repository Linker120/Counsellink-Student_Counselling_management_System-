using System;
using System.Collections.Generic;
using System.Data;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MySql.Data.MySqlClient;
using CounselLinkWeb.Data;
using CounselLinkWeb.Models;

namespace CounselLinkWeb.Controllers
{
    
    [Authorize(Roles = "Administrator")]
    public class UsersController : Controller
    {
        private readonly DbConnectionFactory _connectionFactory;
        private readonly AuditLogger _auditLogger;

        public UsersController(DbConnectionFactory connectionFactory, AuditLogger auditLogger)
        {
            _connectionFactory = connectionFactory;
            _auditLogger = auditLogger;
        }

        
        public async Task<IActionResult> Index()
        {
            var users = new List<AppUser>();

            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();

            using var command = new MySqlCommand(
                "SELECT user_id, username, role, is_active, last_login FROM app_users ORDER BY role, username", connection);
            using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                var user = new AppUser();
                user.UserId = reader.GetInt32("user_id");
                user.Username = reader.GetString("username");
                user.Role = reader.GetString("role");
                user.IsActive = reader.GetBoolean("is_active");
                if (reader["last_login"] != DBNull.Value)
                {
                    user.LastLogin = reader.GetDateTime("last_login");
                }
                users.Add(user);
            }

            return View(users);
        }

        
        [HttpGet]
        public IActionResult Create()
        {
            return View(new AppUser());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(AppUser user)
        {
            if (string.IsNullOrEmpty(user.Password))
            {
                ModelState.AddModelError("Password", "Initial Password is required.");
            }
            if (!ModelState.IsValid)
            {
                return View(user);
            }

            
            PasswordHasher.CreateHash(user.Password, out string hash, out string salt);

            try
            {
                using var connection = _connectionFactory.CreateConnection();
                await connection.OpenAsync();

                using var command = new MySqlCommand(
                    "INSERT INTO app_users (username, password_hash, password_salt, role, is_active) " +
                    "VALUES (@username, @hash, @salt, @role, 1)", connection);
                command.Parameters.AddWithValue("@username", user.Username);
                command.Parameters.AddWithValue("@hash", hash);
                command.Parameters.AddWithValue("@salt", salt);
                command.Parameters.AddWithValue("@role", user.Role);
                await command.ExecuteNonQueryAsync();
                int userId = Convert.ToInt32(await new MySqlCommand("SELECT LAST_INSERT_ID()", connection).ExecuteScalarAsync());
                await _auditLogger.LogAsync(connection, _auditLogger.CurrentUserId(User), "Created user #" + userId);

                TempData["Success"] = "User account '" + user.Username + "' was created.";
                return RedirectToAction("Index");
            }
            catch (MySqlException ex) when (ex.Number == 1062)
            {
                
                ModelState.AddModelError("Username", "Username '" + user.Username + "' already exists.");
                return View(user);
            }
        }

        
        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            AppUser user = await GetUserById(id);
            if (user == null)
            {
                return NotFound();
            }
            return View(user);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, AppUser user)
        {
            if (!ModelState.IsValid)
            {
                return View(user);
            }

            try
            {
                using var connection = _connectionFactory.CreateConnection();
                await connection.OpenAsync();

                using var command = new MySqlCommand(
                    "UPDATE app_users SET username = @username, role = @role WHERE user_id = @id", connection);
                command.Parameters.AddWithValue("@username", user.Username);
                command.Parameters.AddWithValue("@role", user.Role);
                command.Parameters.AddWithValue("@id", id);
                await command.ExecuteNonQueryAsync();
                await _auditLogger.LogAsync(connection, _auditLogger.CurrentUserId(User), "Edited user #" + id);

                TempData["Success"] = "User account '" + user.Username + "' was updated.";
                return RedirectToAction("Index");
            }
            catch (MySqlException ex) when (ex.Number == 1062)
            {
                ModelState.AddModelError("Username", "Username '" + user.Username + "' already exists.");
                return View(user);
            }
        }

        
        
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleActive(int id)
        {
            
            if (id.ToString() == User.FindFirst("UserId").Value)
            {
                TempData["Error"] = "You cannot deactivate your own account.";
                return RedirectToAction("Index");
            }

            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();

            using var command = new MySqlCommand(
                "UPDATE app_users SET is_active = NOT is_active, failed_attempts = 0, locked_until = NULL WHERE user_id = @id", connection);
            command.Parameters.AddWithValue("@id", id);
            await command.ExecuteNonQueryAsync();
            await _auditLogger.LogAsync(connection, _auditLogger.CurrentUserId(User), "Changed status for user #" + id);

            TempData["Success"] = "The account status was changed.";
            return RedirectToAction("Index");
        }

        
        [HttpGet]
        public async Task<IActionResult> ResetPassword(int id)
        {
            AppUser user = await GetUserById(id);
            if (user == null)
            {
                return NotFound();
            }
            return View(user);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetPassword(int id, string newPassword)
        {
            if (string.IsNullOrEmpty(newPassword) || newPassword.Length < 6)
            {
                TempData["Error"] = "The new password must be at least 6 characters.";
                return RedirectToAction("ResetPassword", new { id = id });
            }

            PasswordHasher.CreateHash(newPassword, out string hash, out string salt);

            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();

            using var command = new MySqlCommand(
                "UPDATE app_users SET password_hash = @hash, password_salt = @salt, failed_attempts = 0, locked_until = NULL " +
                "WHERE user_id = @id", connection);
            command.Parameters.AddWithValue("@hash", hash);
            command.Parameters.AddWithValue("@salt", salt);
            command.Parameters.AddWithValue("@id", id);
            await command.ExecuteNonQueryAsync();
            await _auditLogger.LogAsync(connection, _auditLogger.CurrentUserId(User), "Reset password for user #" + id);

            TempData["Success"] = "The password was reset.";
            return RedirectToAction("Index");
        }

        
        private async Task<AppUser> GetUserById(int id)
        {
            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();

            using var command = new MySqlCommand(
                "SELECT user_id, username, role, is_active FROM app_users WHERE user_id = @id", connection);
            command.Parameters.AddWithValue("@id", id);
            using var reader = await command.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                var user = new AppUser();
                user.UserId = reader.GetInt32("user_id");
                user.Username = reader.GetString("username");
                user.Role = reader.GetString("role");
                user.IsActive = reader.GetBoolean("is_active");
                return user;
            }
            return null;
        }
    }
}
