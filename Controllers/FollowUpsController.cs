using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MySql.Data.MySqlClient;
using CounselLinkWeb.Data;
using CounselLinkWeb.Models;

namespace CounselLinkWeb.Controllers
{
    [Authorize(Roles = "Counsellor")]
    public class FollowUpsController : Controller
    {
        private readonly DbConnectionFactory _connectionFactory;
        private readonly AuditLogger _auditLogger;

        public FollowUpsController(DbConnectionFactory connectionFactory, AuditLogger auditLogger)
        {
            _connectionFactory = connectionFactory;
            _auditLogger = auditLogger;
        }

        public async Task<IActionResult> Index()
        {
            if (!TryGetCounsellorId(out int counsellorId))
            {
                return Forbid();
            }

            var followUps = new List<FollowUp>();
            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();

            string query = @"
                SELECT f.follow_up_id, f.counsellor_id, f.student_id,
                       f.due_date, f.description, IFNULL(f.is_completed, 0) AS is_completed,
                       CONCAT(s.first_name, ' ', s.last_name) AS student_name
                FROM follow_ups f
                JOIN students s ON s.student_id = f.student_id
                WHERE f.counsellor_id = @me
                ORDER BY IFNULL(f.is_completed, 0) ASC,
                         CASE WHEN IFNULL(f.is_completed, 0) = 0 AND f.due_date < CURDATE() THEN 0
                              WHEN IFNULL(f.is_completed, 0) = 0 AND f.due_date = CURDATE() THEN 1
                              WHEN IFNULL(f.is_completed, 0) = 0 THEN 2 ELSE 3 END,
                         f.due_date ASC";

            using var command = new MySqlCommand(query, connection);
            command.Parameters.AddWithValue("@me", counsellorId);
            using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                followUps.Add(ReadFollowUp(reader));
            }

            return View(followUps);
        }

        [HttpGet]
        public async Task<IActionResult> Create(int sessionId)
        {
            if (!TryGetCounsellorId(out int counsellorId))
            {
                return Forbid();
            }

            FollowUp followUp = await GetSessionForFollowUp(sessionId, counsellorId);
            if (followUp == null)
            {
                return NotFound();
            }

            followUp.DueDate = DateTime.Today;
            return View(followUp);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(int sessionId, FollowUp followUp)
        {
            if (!TryGetCounsellorId(out int counsellorId))
            {
                return Forbid();
            }

            FollowUp sessionDetails = await GetSessionForFollowUp(sessionId, counsellorId);
            if (sessionDetails == null)
            {
                return NotFound();
            }

            if (!followUp.DueDate.HasValue)
            {
                ModelState.AddModelError(nameof(FollowUp.DueDate), "Due date is required.");
            }
            else if (followUp.DueDate.Value.Date < DateTime.Today)
            {
                ModelState.AddModelError(nameof(FollowUp.DueDate), "Due date must be today or later.");
            }

            followUp.SessionId = sessionDetails.SessionId;
            followUp.StudentId = sessionDetails.StudentId;
            followUp.CounsellorId = sessionDetails.CounsellorId;
            followUp.StudentName = sessionDetails.StudentName;
            followUp.Description = followUp.Description?.Trim();

            if (string.IsNullOrEmpty(followUp.Description))
            {
                ModelState.Remove(nameof(FollowUp.Description));
                ModelState.AddModelError(nameof(FollowUp.Description), "Description is required.");
            }

            if (!ModelState.IsValid)
            {
                return View(followUp);
            }

            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();
            using var command = new MySqlCommand(
                "INSERT INTO follow_ups (counsellor_id, student_id, due_date, description, is_completed) " +
                "VALUES (@counsellorId, @studentId, @dueDate, @description, 0)", connection);
            command.Parameters.AddWithValue("@counsellorId", followUp.CounsellorId);
            command.Parameters.AddWithValue("@studentId", followUp.StudentId);
            command.Parameters.AddWithValue("@dueDate", followUp.DueDate.Value.Date);
            command.Parameters.AddWithValue("@description", followUp.Description);
            await command.ExecuteNonQueryAsync();
            int followUpId = Convert.ToInt32(await new MySqlCommand("SELECT LAST_INSERT_ID()", connection).ExecuteScalarAsync());
            await _auditLogger.LogAsync(connection, _auditLogger.CurrentUserId(User), "Created follow-up #" + followUpId);

            TempData["Success"] = "The follow-up was planned.";
            return RedirectToAction("Index");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Complete(int id)
        {
            if (!TryGetCounsellorId(out int counsellorId))
            {
                return Forbid();
            }

            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();
            using var command = new MySqlCommand(
                "UPDATE follow_ups SET is_completed = 1 " +
                "WHERE follow_up_id = @id AND counsellor_id = @me AND IFNULL(is_completed, 0) = 0", connection);
            command.Parameters.AddWithValue("@id", id);
            command.Parameters.AddWithValue("@me", counsellorId);

            if (await command.ExecuteNonQueryAsync() == 0)
            {
                return NotFound();
            }

            await _auditLogger.LogAsync(connection, _auditLogger.CurrentUserId(User), "Completed follow-up #" + id);
            TempData["Success"] = "The follow-up was marked as completed.";
            return RedirectToAction("Index");
        }

        private async Task<FollowUp> GetSessionForFollowUp(int sessionId, int counsellorId)
        {
            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();
            using var command = new MySqlCommand(
                "SELECT cs.session_id, cs.counsellor_id, a.student_id, " +
                "CONCAT(s.first_name, ' ', s.last_name) AS student_name " +
                "FROM counselling_sessions cs " +
                "JOIN appointments a ON a.appointment_id = cs.appointment_id " +
                "JOIN students s ON s.student_id = a.student_id " +
                "WHERE cs.session_id = @sessionId", connection);
            command.Parameters.AddWithValue("@sessionId", sessionId);
            using var reader = await command.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                int sessionCounsellorId = Convert.ToInt32(reader["counsellor_id"]);
                if (sessionCounsellorId != counsellorId)
                {
                    return null;
                }

                return new FollowUp
                {
                    SessionId = Convert.ToInt32(reader["session_id"]),
                    CounsellorId = sessionCounsellorId,
                    StudentId = Convert.ToInt32(reader["student_id"]),
                    StudentName = Convert.ToString(reader["student_name"])
                };
            }
            return null;
        }

        private FollowUp ReadFollowUp(DbDataReader reader)
        {
            return new FollowUp
            {
                FollowUpId = Convert.ToInt32(reader["follow_up_id"]),
                StudentId = Convert.ToInt32(reader["student_id"]),
                CounsellorId = Convert.ToInt32(reader["counsellor_id"]),
                DueDate = Convert.ToDateTime(reader["due_date"]),
                Description = Convert.ToString(reader["description"]),
                IsCompleted = Convert.ToBoolean(reader["is_completed"]),
                StudentName = Convert.ToString(reader["student_name"])
            };
        }

        private bool TryGetCounsellorId(out int counsellorId)
        {
            return int.TryParse(User.FindFirst("CounsellorId")?.Value, out counsellorId) && counsellorId > 0;
        }
    }
}
