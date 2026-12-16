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
    
    
    
    
    
    [Authorize]
    public class AppointmentsController : Controller
    {
        private readonly DbConnectionFactory _connectionFactory;
        private readonly AuditLogger _auditLogger;

        
        private readonly string[] statuses = { "Pending", "Confirmed", "Completed", "Cancelled", "No-show" };

        
        private const string SelectAppointments = @"
            SELECT a.appointment_id, a.student_id, a.counsellor_id,
                   a.appointment_date, a.appointment_time,
                   IFNULL(a.status, 'Pending') AS status,
                   a.reason, a.cancellation_reason,
                   CONCAT(s.first_name, ' ', s.last_name) AS student_name,
                   s.registration_number,
                   CONCAT(c.first_name, ' ', c.last_name) AS counsellor_name
            FROM appointments a
            JOIN students s ON a.student_id = s.student_id
            JOIN counsellors c ON a.counsellor_id = c.counsellor_id";

        public AppointmentsController(DbConnectionFactory connectionFactory, AuditLogger auditLogger)
        {
            _connectionFactory = connectionFactory;
            _auditLogger = auditLogger;
        }

        
        
        public async Task<IActionResult> Index(string status, string search, DateTime? dateFrom, DateTime? dateTo,
                                               int? counsellorId, int? studentId)
        {
            
            if (User.IsInRole("Student"))
            {
                studentId = MyStudentId();
            }
            if (User.IsInRole("Counsellor"))
            {
                counsellorId = MyCounsellorId();
            }

            var appointments = new List<Appointment>();

            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();

            
            string query = SelectAppointments + " WHERE 1 = 1";

            if (!string.IsNullOrEmpty(status))
            {
                query += " AND IFNULL(a.status, 'Pending') = @status";
            }
            if (!string.IsNullOrEmpty(search))
            {
                query += @" AND (s.registration_number LIKE @search
                              OR CONCAT(s.first_name, ' ', s.last_name) LIKE @search
                              OR CONCAT(c.first_name, ' ', c.last_name) LIKE @search
                              OR a.reason LIKE @search)";
            }
            if (dateFrom != null)
            {
                query += " AND a.appointment_date >= @dateFrom";
            }
            if (dateTo != null)
            {
                query += " AND a.appointment_date <= @dateTo";
            }
            if (counsellorId != null)
            {
                query += " AND a.counsellor_id = @counsellorId";
            }
            if (studentId != null)
            {
                query += " AND a.student_id = @studentId";
            }
            query += " ORDER BY a.appointment_date DESC, a.appointment_time DESC";

            using var command = new MySqlCommand(query, connection);
            command.Parameters.AddWithValue("@status", status);
            command.Parameters.AddWithValue("@search", "%" + search + "%");
            command.Parameters.AddWithValue("@dateFrom", dateFrom);
            command.Parameters.AddWithValue("@dateTo", dateTo);
            command.Parameters.AddWithValue("@counsellorId", counsellorId);
            command.Parameters.AddWithValue("@studentId", studentId);

            
            bool notLinked = (User.IsInRole("Student") && studentId == null) ||
                             (User.IsInRole("Counsellor") && counsellorId == null);
            if (!notLinked)
            {
                using var reader = await command.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    appointments.Add(ReadAppointment(reader));
                }
            }

            
            ViewData["Search"] = search;
            ViewData["Status"] = status;
            ViewData["DateFrom"] = dateFrom?.ToString("yyyy-MM-dd");
            ViewData["DateTo"] = dateTo?.ToString("yyyy-MM-dd");
            await LoadDropDowns();
            ViewBag.Statuses = new SelectList(statuses, status);
            ViewBag.Students = new SelectList((List<SelectListItem>)ViewBag.Students, "Value", "Text", studentId);
            ViewBag.Counsellors = new SelectList((List<SelectListItem>)ViewBag.Counsellors, "Value", "Text", counsellorId);
            return View(appointments);
        }

        
        
        public async Task<IActionResult> Details(int id)
        {
            Appointment appointment = await GetAppointmentById(id);
            if (appointment == null)
            {
                return NotFound();
            }
            if (!CanSee(appointment))
            {
                return Forbid();
            }

            
            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();
            using var command = new MySqlCommand("SELECT session_id FROM counselling_sessions WHERE appointment_id = @id", connection);
            command.Parameters.AddWithValue("@id", id);
            ViewBag.SessionId = await command.ExecuteScalarAsync();

            return View(appointment);
        }

        
        
        [HttpGet]
        public async Task<IActionResult> Create(int? studentId)
        {
            
            if (User.IsInRole("Student"))
            {
                if (MyStudentId() == null)
                {
                    TempData["Error"] = "Your login is not linked to a student record. Please contact the administrator.";
                    return RedirectToAction("Index");
                }
                studentId = MyStudentId();
            }

            
            DateTime date = DateTime.Today.AddDays(1);
            while (date.DayOfWeek == DayOfWeek.Saturday || date.DayOfWeek == DayOfWeek.Sunday)
            {
                date = date.AddDays(1);
            }

            var appointment = new Appointment();
            appointment.StudentId = studentId;
            appointment.AppointmentDate = date;
            appointment.AppointmentTime = new TimeSpan(9, 0, 0);

            await LoadDropDowns();
            return View(appointment);
        }

        
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Appointment appointment)
        {
            
            if (User.IsInRole("Student"))
            {
                if (MyStudentId() == null)
                {
                    TempData["Error"] = "Your login is not linked to a student record. Please contact the administrator.";
                    return RedirectToAction("Index");
                }
                appointment.StudentId = MyStudentId();
                ModelState.Remove("StudentId");
            }

            
            appointment.Status = "Pending";

            if (ModelState.IsValid)
            {
                await CheckBookingRules(appointment);
            }

            if (!ModelState.IsValid)
            {
                await LoadDropDowns();
                return View(appointment);
            }

            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();

            string query = @"INSERT INTO appointments
                                (student_id, counsellor_id, appointment_date, appointment_time, status, reason)
                             VALUES
                                (@studentId, @counsellorId, @date, @time, 'Pending', @reason)";

            using var command = new MySqlCommand(query, connection);
            command.Parameters.AddWithValue("@studentId", appointment.StudentId);
            command.Parameters.AddWithValue("@counsellorId", appointment.CounsellorId);
            command.Parameters.AddWithValue("@date", appointment.AppointmentDate);
            command.Parameters.AddWithValue("@time", appointment.AppointmentTime);
            command.Parameters.AddWithValue("@reason", appointment.Reason);

            await command.ExecuteNonQueryAsync();
            int appointmentId = Convert.ToInt32(await new MySqlCommand("SELECT LAST_INSERT_ID()", connection).ExecuteScalarAsync());
            await _auditLogger.LogAsync(connection, _auditLogger.CurrentUserId(User), "Created appointment #" + appointmentId);

            TempData["Success"] = "Appointment booked for " + appointment.AppointmentDate.Value.ToString("dd MMM yyyy") +
                                  " at " + appointment.AppointmentTime.Value.ToString(@"hh\:mm") +
                                  ". Its status is Pending until the counsellor confirms it.";
            return RedirectToAction("Index");
        }

        
        
        
        [HttpGet]
        [Authorize(Roles = "Administrator,Counsellor")]
        public async Task<IActionResult> Edit(int id)
        {
            Appointment appointment = await GetAppointmentById(id);
            if (appointment == null)
            {
                return NotFound();
            }
            if (!CanSee(appointment))
            {
                return Forbid();
            }

            await LoadDropDowns(appointment.StudentId, appointment.CounsellorId);
            ViewBag.Statuses = new SelectList(
                Array.FindAll(statuses, status => status != "Cancelled" || appointment.Status == "Cancelled"),
                appointment.Status);
            return View(appointment);
        }


        [HttpPost]
        [Authorize(Roles = "Administrator,Counsellor")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, Appointment appointment)
        {
            appointment.AppointmentId = id;

            Appointment oldAppointment = await GetAppointmentById(id);
            if (oldAppointment == null)
            {
                return NotFound();
            }
            if (!CanSee(oldAppointment))
            {
                return Forbid();
            }
            
            if (User.IsInRole("Counsellor"))
            {
                appointment.CounsellorId = oldAppointment.CounsellorId;
                ModelState.Remove("CounsellorId");
            }

            if (!Array.Exists(statuses, status => status == appointment.Status))
            {
                ModelState.AddModelError("Status", "Please choose a valid appointment status.");
            }
            else if (appointment.Status == "Cancelled" && oldAppointment.Status != "Cancelled")
            {
                ModelState.AddModelError("Status", "Use the cancellation page to cancel an appointment.");
            }

            bool bookingDetailsChanged = appointment.AppointmentDate != oldAppointment.AppointmentDate ||
                                         appointment.AppointmentTime != oldAppointment.AppointmentTime ||
                                         appointment.CounsellorId != oldAppointment.CounsellorId;

            if (ModelState.IsValid)
            {

                DateTime startTime = appointment.AppointmentDate.Value.Date + appointment.AppointmentTime.Value;
                if ((appointment.Status == "Completed" || appointment.Status == "No-show") && startTime > DateTime.Now)
                {
                    ModelState.AddModelError("Status", "An appointment can only be marked as " + appointment.Status +
                                                       " after its start time.");
                }


                if (bookingDetailsChanged)
                {
                    await CheckBookingRules(appointment);
                }
            }

            if (!ModelState.IsValid)
            {
                await LoadDropDowns(oldAppointment.StudentId, oldAppointment.CounsellorId);
                ViewBag.Statuses = new SelectList(
                    Array.FindAll(statuses, status => status != "Cancelled" || oldAppointment.Status == "Cancelled"),
                    appointment.Status);
                return View(appointment);
            }

            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();

            string query = @"UPDATE appointments SET
                                student_id = @studentId,
                                counsellor_id = @counsellorId,
                                appointment_date = @date,
                                appointment_time = @time,
                                status = @status,
                                reason = @reason,
                                cancellation_reason = @cancellationReason
                             WHERE appointment_id = @id";

            using var command = new MySqlCommand(query, connection);
            command.Parameters.AddWithValue("@studentId", appointment.StudentId);
            command.Parameters.AddWithValue("@counsellorId", appointment.CounsellorId);
            command.Parameters.AddWithValue("@date", appointment.AppointmentDate);
            command.Parameters.AddWithValue("@time", appointment.AppointmentTime);
            command.Parameters.AddWithValue("@status", appointment.Status);
            command.Parameters.AddWithValue("@reason", appointment.Reason);
            command.Parameters.AddWithValue("@cancellationReason",
                oldAppointment.Status == "Cancelled" && appointment.Status != "Cancelled"
                    ? DBNull.Value
                    : (object)oldAppointment.CancellationReason);
            command.Parameters.AddWithValue("@id", id);

            await command.ExecuteNonQueryAsync();
            await _auditLogger.LogAsync(connection, _auditLogger.CurrentUserId(User), "Edited appointment #" + id);

            TempData["Success"] = "Appointment #" + id + " was updated successfully.";
            return RedirectToAction("Index");
        }

        [HttpGet]
        [Authorize(Roles = "Administrator,Counsellor")]
        public async Task<IActionResult> Cancel(int id)
        {
            Appointment appointment = await GetAppointmentById(id);
            if (appointment == null)
            {
                return NotFound();
            }
            if (!CanSee(appointment))
            {
                return Forbid();
            }
            if (appointment.Status != "Pending" && appointment.Status != "Confirmed")
            {
                TempData["Error"] = "Only Pending or Confirmed appointments can be cancelled.";
                return RedirectToAction("Details", new { id = id });
            }

            return View(appointment);
        }

        [HttpPost]
        [Authorize(Roles = "Administrator,Counsellor")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Cancel(int id, string cancellationReason)
        {
            Appointment appointment = await GetAppointmentById(id);
            if (appointment == null)
            {
                return NotFound();
            }
            if (!CanSee(appointment))
            {
                return Forbid();
            }
            if (appointment.Status != "Pending" && appointment.Status != "Confirmed")
            {
                TempData["Error"] = "Only Pending or Confirmed appointments can be cancelled.";
                return RedirectToAction("Details", new { id = id });
            }

            appointment.CancellationReason = cancellationReason?.Trim();
            if (string.IsNullOrWhiteSpace(appointment.CancellationReason) || appointment.CancellationReason.Length < 3)
            {
                ModelState.AddModelError(nameof(Appointment.CancellationReason), "Cancellation reason must be between 3 and 255 characters.");
            }
            else if (appointment.CancellationReason.Length > 255)
            {
                ModelState.AddModelError(nameof(Appointment.CancellationReason), "Cancellation reason must be 255 characters or less.");
            }

            if (!ModelState.IsValid)
            {
                return View(appointment);
            }

            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();
            using var command = new MySqlCommand(
                "UPDATE appointments SET status = 'Cancelled', cancellation_reason = @reason " +
                "WHERE appointment_id = @id AND IFNULL(status, 'Pending') IN ('Pending', 'Confirmed')", connection);
            command.Parameters.AddWithValue("@reason", appointment.CancellationReason);
            command.Parameters.AddWithValue("@id", id);
            if (await command.ExecuteNonQueryAsync() == 0)
            {
                TempData["Error"] = "This appointment is no longer available to cancel.";
                return RedirectToAction("Details", new { id = id });
            }

            await _auditLogger.LogAsync(connection, _auditLogger.CurrentUserId(User), "Changed status for appointment #" + id + " to Cancelled");
            TempData["Success"] = "Appointment #" + id + " was cancelled.";
            return RedirectToAction("Details", new { id = id });
        }

        [HttpGet]
        [Authorize(Roles = "Administrator")]
        public async Task<IActionResult> Delete(int id)
        {
            Appointment appointment = await GetAppointmentById(id);
            if (appointment == null)
            {
                return NotFound();
            }

            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();
            using var command = new MySqlCommand(
                "SELECT COUNT(*) FROM counselling_sessions WHERE appointment_id = @id", connection);
            command.Parameters.AddWithValue("@id", id);
            ViewBag.HasNote = Convert.ToInt32(await command.ExecuteScalarAsync()) > 0;

            return View(appointment);
        }


        [HttpPost, ActionName("Delete")]
        [Authorize(Roles = "Administrator")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();

            using var command = new MySqlCommand("DELETE FROM appointments WHERE appointment_id = @id", connection);
            command.Parameters.AddWithValue("@id", id);
            await command.ExecuteNonQueryAsync();
            await _auditLogger.LogAsync(connection, _auditLogger.CurrentUserId(User), "Deleted appointment #" + id);

            TempData["Success"] = "Appointment #" + id + " was deleted.";
            return RedirectToAction("Index");
        }

        [HttpPost]
        [Authorize(Roles = "Administrator,Counsellor")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangeStatus(int id, string status, string returnUrl = null)
        {
            Appointment appointment = await GetAppointmentById(id);
            if (appointment == null)
            {
                return NotFound();
            }
            if (!CanSee(appointment))
            {
                return Forbid();
            }

            string error = null;
            if (status != "Pending" && status != "Confirmed" && status != "Completed")
            {
                error = "Please choose Pending, Confirmed or Completed. Use the cancellation page to cancel an appointment.";
            }
            else if (status == "Completed")
            {
                if (appointment.AppointmentDate.Value.Date + appointment.AppointmentTime.Value > DateTime.Now)
                {
                    error = "An appointment can only be marked as Completed after its start time.";
                }
            }

            if (error != null)
            {
                TempData["Error"] = error;
                if (Url.IsLocalUrl(returnUrl))
                {
                    return Redirect(returnUrl);
                }
                return RedirectToAction("Details", "Students", new { id = appointment.StudentId });
            }

            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();
            using var command = new MySqlCommand(
                "UPDATE appointments SET status = @status, cancellation_reason = @cancellationReason WHERE appointment_id = @id", connection);
            command.Parameters.AddWithValue("@status", status);
            command.Parameters.AddWithValue("@cancellationReason",
                appointment.Status == "Cancelled" ? DBNull.Value : (object)appointment.CancellationReason);
            command.Parameters.AddWithValue("@id", id);
            await command.ExecuteNonQueryAsync();
            await _auditLogger.LogAsync(connection, _auditLogger.CurrentUserId(User), "Changed status for appointment #" + id + " to " + status);

            TempData["Success"] = "Appointment #" + id + " is now " + status + ".";
            if (Url.IsLocalUrl(returnUrl))
            {
                return Redirect(returnUrl);
            }
            return RedirectToAction("Details", "Students", new { id = appointment.StudentId });
        }


        private async Task CheckBookingRules(Appointment appointment)
        {
            DateTime date = appointment.AppointmentDate.Value.Date;
            TimeSpan time = appointment.AppointmentTime.Value;

            
            if (date + time <= DateTime.Now)
            {
                ModelState.AddModelError("AppointmentDate", "Date and Time cannot be in the past.");
                return;
            }

            List<CounsellorAvailability> availability = await GetCounsellorAvailability(appointment.CounsellorId.Value);
            bool fitsAvailability = false;
            foreach (CounsellorAvailability period in availability)
            {
                if (period.DayOfWeek == date.DayOfWeek.ToString() &&
                    time >= period.StartTime.Value && time.Add(TimeSpan.FromHours(1)) <= period.EndTime.Value)
                {
                    fitsAvailability = true;
                    break;
                }
            }

            if (!fitsAvailability)
            {
                string availableTimes = availability.Count == 0
                    ? "No available times are set."
                    : string.Join(", ", availability.ConvertAll(period =>
                        period.DayOfWeek + " " + period.StartTime.Value.ToString(@"hh\:mm") + "-" + period.EndTime.Value.ToString(@"hh\:mm")));
                ModelState.AddModelError("AppointmentTime",
                    "A one-hour appointment must fit completely inside an available period. Available times: " + availableTimes);
                return;
            }


            if (await HasAppointmentAtSameTime("counsellor_id", appointment.CounsellorId.Value, appointment))
            {
                ModelState.AddModelError("AppointmentTime", "This counsellor already has an appointment that overlaps this time.");
            }

            
            if (await HasAppointmentAtSameTime("student_id", appointment.StudentId.Value, appointment))
            {
                ModelState.AddModelError("AppointmentTime", "This student already has another appointment that overlaps this time.");
            }

            
            if (!await IsCounsellorActive(appointment.CounsellorId.Value))
            {
                ModelState.AddModelError("CounsellorId", "This counsellor is not active. Please choose another counsellor.");
            }

            if (!await IsStudentActive(appointment.StudentId.Value))
            {
                ModelState.AddModelError(User.IsInRole("Student") ? "" : "StudentId",
                    "This student is not active and cannot have new or open appointments.");
            }
        }

        
        
        private async Task<List<CounsellorAvailability>> GetCounsellorAvailability(int counsellorId)
        {
            var availability = new List<CounsellorAvailability>();
            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();
            using var command = new MySqlCommand(
                "SELECT day_of_week, start_time, end_time FROM counsellor_availability " +
                "WHERE counsellor_id = @counsellorId ORDER BY FIELD(day_of_week, 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday'), start_time", connection);
            command.Parameters.AddWithValue("@counsellorId", counsellorId);
            using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                availability.Add(new CounsellorAvailability
                {
                    DayOfWeek = reader.GetString("day_of_week"),
                    StartTime = (TimeSpan)reader["start_time"],
                    EndTime = (TimeSpan)reader["end_time"]
                });
            }

            if (availability.Count == 0)
            {
                foreach (string day in new[] { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday" })
                {
                    availability.Add(new CounsellorAvailability
                    {
                        DayOfWeek = day,
                        StartTime = new TimeSpan(8, 0, 0),
                        EndTime = new TimeSpan(17, 0, 0)
                    });
                }
            }

            return availability;
        }

        private async Task<bool> HasAppointmentAtSameTime(string column, int personId, Appointment appointment)
        {
            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();

            string query = "SELECT COUNT(*) FROM appointments" +
                           " WHERE " + column + " = @personId" +
                           " AND appointment_date = @date" +
                           " AND IFNULL(status, 'Pending') <> 'Cancelled'" +
                           " AND appointment_id <> @appointmentId" +                                  
                           " AND ABS(TIME_TO_SEC(appointment_time) - TIME_TO_SEC(@time)) < 3600";   

            using var command = new MySqlCommand(query, connection);
            command.Parameters.AddWithValue("@personId", personId);
            command.Parameters.AddWithValue("@date", appointment.AppointmentDate.Value.Date);
            command.Parameters.AddWithValue("@time", appointment.AppointmentTime.Value);
            command.Parameters.AddWithValue("@appointmentId", appointment.AppointmentId);

            int count = Convert.ToInt32(await command.ExecuteScalarAsync());
            return count > 0;
        }

        private async Task<bool> IsCounsellorActive(int counsellorId)
        {
            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();

            using var command = new MySqlCommand(
                "SELECT COUNT(*) FROM counsellors c " +
                "JOIN app_users u ON u.user_id = c.user_id " +
                "WHERE c.counsellor_id = @id AND IFNULL(c.availability_status, 1) = 1 AND u.is_active = 1", connection);
            command.Parameters.AddWithValue("@id", counsellorId);

            int count = Convert.ToInt32(await command.ExecuteScalarAsync());
            return count > 0;
        }

        private async Task<bool> IsStudentActive(int studentId)
        {
            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();

            using var command = new MySqlCommand(
                "SELECT COUNT(*) FROM students WHERE student_id = @id AND IFNULL(is_active, 1) = 1", connection);
            command.Parameters.AddWithValue("@id", studentId);

            int count = Convert.ToInt32(await command.ExecuteScalarAsync());
            return count > 0;
        }




        private int? MyStudentId()
        {
            int id = Convert.ToInt32(User.FindFirst("StudentId")?.Value);
            if (id == 0) return null;
            return id;
        }

        private int? MyCounsellorId()
        {
            int id = Convert.ToInt32(User.FindFirst("CounsellorId")?.Value);
            if (id == 0) return null;
            return id;
        }

        
        private bool CanSee(Appointment appointment)
        {
            if (User.IsInRole("Administrator")) return true;
            if (User.IsInRole("Counsellor")) return appointment.CounsellorId == MyCounsellorId();
            if (User.IsInRole("Student")) return appointment.StudentId == MyStudentId();
            return false;
        }

        

        
        private async Task<Appointment> GetAppointmentById(int id)
        {
            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();

            using var command = new MySqlCommand(SelectAppointments + " WHERE a.appointment_id = @id", connection);
            command.Parameters.AddWithValue("@id", id);

            using var reader = await command.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                return ReadAppointment(reader);
            }
            return null;
        }

        
        private Appointment ReadAppointment(DbDataReader reader)
        {
            var appointment = new Appointment();
            appointment.AppointmentId = reader.GetInt32("appointment_id");
            appointment.StudentId = reader.GetInt32("student_id");
            appointment.CounsellorId = reader.GetInt32("counsellor_id");
            appointment.AppointmentDate = reader.GetDateTime("appointment_date");
            appointment.AppointmentTime = (TimeSpan)reader["appointment_time"];
            appointment.Status = reader.GetString("status");
            appointment.Reason = reader.GetString("reason");
            appointment.CancellationReason = reader["cancellation_reason"] == DBNull.Value
                ? null
                : reader.GetString("cancellation_reason");
            appointment.StudentName = reader.GetString("student_name");
            appointment.StudentRegistrationNumber = reader.GetString("registration_number");
            appointment.CounsellorName = reader.GetString("counsellor_name");
            return appointment;
        }

        
        private async Task LoadDropDowns(int? currentStudentId = null, int? currentCounsellorId = null)
        {
            var students = new List<SelectListItem>();
            var counsellors = new List<SelectListItem>();

            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();

            
            using (var command = new MySqlCommand(
                "SELECT student_id, first_name, last_name, registration_number FROM students " +
                "WHERE is_active = 1 OR is_active IS NULL OR student_id = @current ORDER BY first_name, last_name", connection))
            {
                command.Parameters.AddWithValue("@current", currentStudentId);
                using var reader = await command.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    string text = reader.GetString("first_name") + " " + reader.GetString("last_name") +
                                  " (" + reader.GetString("registration_number") + ")";
                    students.Add(new SelectListItem(text, reader.GetInt32("student_id").ToString()));
                }
            }


            using (var command = new MySqlCommand(
                "SELECT c.counsellor_id, c.first_name, c.last_name, c.specialization, " +
                "COALESCE((SELECT GROUP_CONCAT(CONCAT(ca.day_of_week, ' ', TIME_FORMAT(ca.start_time, '%H:%i'), '-', TIME_FORMAT(ca.end_time, '%H:%i')) " +
                "ORDER BY FIELD(ca.day_of_week, 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday'), ca.start_time SEPARATOR ', ') " +
                "FROM counsellor_availability ca WHERE ca.counsellor_id = c.counsellor_id), 'Monday-Friday 08:00-17:00') AS working_hours " +
                "FROM counsellors c JOIN app_users u ON u.user_id = c.user_id " +
                "WHERE ((c.availability_status = 1 OR c.availability_status IS NULL) AND u.is_active = 1) " +
                "OR c.counsellor_id = @current ORDER BY c.first_name, c.last_name", connection))
            {
                command.Parameters.AddWithValue("@current", currentCounsellorId);
                using var reader = await command.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    string text = reader.GetString("first_name") + " " + reader.GetString("last_name") +
                                  " - " + reader.GetString("specialization") + " (" + reader.GetString("working_hours") + ")";
                    counsellors.Add(new SelectListItem(text, reader.GetInt32("counsellor_id").ToString()));
                }
            }

            ViewBag.Students = students;
            ViewBag.Counsellors = counsellors;
            ViewBag.Statuses = new SelectList(statuses);
        }
    }
}
