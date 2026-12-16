using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using MySql.Data.MySqlClient;
using CounselLinkWeb.Data;
using CounselLinkWeb.Models;

namespace CounselLinkWeb.Controllers
{
    [Authorize(Roles = "Counsellor")]
    public class AvailabilityController : Controller
    {
        private readonly DbConnectionFactory _connectionFactory;
        private readonly AuditLogger _auditLogger;
        private static readonly string[] weekdays = { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday" };

        public AvailabilityController(DbConnectionFactory connectionFactory, AuditLogger auditLogger)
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

            var availability = new List<CounsellorAvailability>();
            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();
            using var command = new MySqlCommand(
                "SELECT availability_id, counsellor_id, day_of_week, start_time, end_time " +
                "FROM counsellor_availability WHERE counsellor_id = @counsellorId " +
                "ORDER BY FIELD(day_of_week, 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday'), start_time", connection);
            command.Parameters.AddWithValue("@counsellorId", counsellorId);
            using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                availability.Add(ReadAvailability(reader));
            }

            return View(availability);
        }

        [HttpGet]
        public IActionResult Create()
        {
            LoadWeekdays();
            return View(new CounsellorAvailability());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(CounsellorAvailability availability)
        {
            if (!TryGetCounsellorId(out int counsellorId))
            {
                return Forbid();
            }

            availability.CounsellorId = counsellorId;
            if (!Array.Exists(weekdays, day => day == availability.DayOfWeek))
            {
                ModelState.AddModelError(nameof(availability.DayOfWeek), "Availability can only be set from Monday to Friday.");
            }

            if (availability.StartTime.HasValue && availability.EndTime.HasValue)
            {
                TimeSpan openingTime = new TimeSpan(8, 0, 0);
                TimeSpan closingTime = new TimeSpan(17, 0, 0);
                if (availability.StartTime.Value < openingTime || availability.EndTime.Value > closingTime ||
                    availability.EndTime.Value - availability.StartTime.Value < TimeSpan.FromHours(1))
                {
                    ModelState.AddModelError(nameof(availability.StartTime),
                        "Choose a time between 08:00 and 17:00, with a period of at least one hour.");
                }
            }

            if (ModelState.IsValid)
            {
                using var connection = _connectionFactory.CreateConnection();
                await connection.OpenAsync();
                using var overlapCommand = new MySqlCommand(
                    "SELECT COUNT(*) FROM counsellor_availability " +
                    "WHERE counsellor_id = @counsellorId AND day_of_week = @day " +
                    "AND start_time < @endTime AND end_time > @startTime", connection);
                overlapCommand.Parameters.AddWithValue("@counsellorId", counsellorId);
                overlapCommand.Parameters.AddWithValue("@day", availability.DayOfWeek);
                overlapCommand.Parameters.AddWithValue("@startTime", availability.StartTime.Value);
                overlapCommand.Parameters.AddWithValue("@endTime", availability.EndTime.Value);

                if (Convert.ToInt32(await overlapCommand.ExecuteScalarAsync()) > 0)
                {
                    ModelState.AddModelError(string.Empty, "This time overlaps another availability period on the selected day.");
                }
                else
                {
                    using var command = new MySqlCommand(
                        "INSERT INTO counsellor_availability (counsellor_id, day_of_week, start_time, end_time) " +
                        "VALUES (@counsellorId, @day, @startTime, @endTime)", connection);
                    command.Parameters.AddWithValue("@counsellorId", counsellorId);
                    command.Parameters.AddWithValue("@day", availability.DayOfWeek);
                    command.Parameters.AddWithValue("@startTime", availability.StartTime.Value);
                    command.Parameters.AddWithValue("@endTime", availability.EndTime.Value);
                    await command.ExecuteNonQueryAsync();
                    int availabilityId = Convert.ToInt32(await new MySqlCommand("SELECT LAST_INSERT_ID()", connection).ExecuteScalarAsync());
                    await _auditLogger.LogAsync(connection, _auditLogger.CurrentUserId(User), "Created availability #" + availabilityId);

                    TempData["Success"] = "Availability was added.";
                    return RedirectToAction("Index");
                }
            }

            LoadWeekdays();
            return View(availability);
        }

        [HttpGet]
        public async Task<IActionResult> Delete(int id)
        {
            if (!TryGetCounsellorId(out int counsellorId))
            {
                return Forbid();
            }

            CounsellorAvailability availability = await GetAvailability(id, counsellorId);
            if (availability == null)
            {
                return NotFound();
            }

            return View(availability);
        }

        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            if (!TryGetCounsellorId(out int counsellorId))
            {
                return Forbid();
            }

            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();
            using var command = new MySqlCommand(
                "DELETE FROM counsellor_availability WHERE availability_id = @id AND counsellor_id = @counsellorId", connection);
            command.Parameters.AddWithValue("@id", id);
            command.Parameters.AddWithValue("@counsellorId", counsellorId);
            if (await command.ExecuteNonQueryAsync() == 0)
            {
                return NotFound();
            }

            await _auditLogger.LogAsync(connection, _auditLogger.CurrentUserId(User), "Deleted availability #" + id);
            TempData["Success"] = "Availability was deleted.";
            return RedirectToAction("Index");
        }

        private async Task<CounsellorAvailability> GetAvailability(int id, int counsellorId)
        {
            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();
            using var command = new MySqlCommand(
                "SELECT availability_id, counsellor_id, day_of_week, start_time, end_time " +
                "FROM counsellor_availability WHERE availability_id = @id AND counsellor_id = @counsellorId", connection);
            command.Parameters.AddWithValue("@id", id);
            command.Parameters.AddWithValue("@counsellorId", counsellorId);
            using var reader = await command.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                return ReadAvailability(reader);
            }
            return null;
        }

        private CounsellorAvailability ReadAvailability(DbDataReader reader)
        {
            return new CounsellorAvailability
            {
                AvailabilityId = Convert.ToInt32(reader["availability_id"]),
                CounsellorId = Convert.ToInt32(reader["counsellor_id"]),
                DayOfWeek = Convert.ToString(reader["day_of_week"]),
                StartTime = (TimeSpan)reader["start_time"],
                EndTime = (TimeSpan)reader["end_time"]
            };
        }

        private void LoadWeekdays()
        {
            ViewBag.Weekdays = new SelectList(weekdays);
        }

        private bool TryGetCounsellorId(out int counsellorId)
        {
            return int.TryParse(User.FindFirstValue("CounsellorId"), out counsellorId) && counsellorId > 0;
        }
    }
}
