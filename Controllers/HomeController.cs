using System;
using System.Data;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MySql.Data.MySqlClient;
using CounselLinkWeb.Data;
using CounselLinkWeb.Models;

namespace CounselLinkWeb.Controllers
{
    public class HomeController : Controller
    {
        private readonly DbConnectionFactory _connectionFactory;

        public HomeController(DbConnectionFactory connectionFactory)
        {
            _connectionFactory = connectionFactory;
        }

        
        
        [Authorize]
        public async Task<IActionResult> Index()
        {
            var model = new DashboardViewModel();

            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();

            
            string onlyMine = "";
            int me = 0;
            if (User.IsInRole("Student"))
            {
                onlyMine = " AND a.student_id = @me";
                me = Convert.ToInt32(User.FindFirst("StudentId")?.Value);
            }
            if (User.IsInRole("Counsellor"))
            {
                onlyMine = " AND a.counsellor_id = @me";
                me = Convert.ToInt32(User.FindFirst("CounsellorId")?.Value);
            }

            
            model.TotalStudents = await CountRows(connection, "SELECT COUNT(*) FROM students", me);
            model.ActiveStudents = await CountRows(connection, "SELECT COUNT(*) FROM students WHERE IFNULL(is_active, 1) = 1", me);
            model.ActiveCounsellors = await CountRows(connection,
                "SELECT COUNT(*) FROM counsellors c JOIN app_users u ON u.user_id = c.user_id " +
                "WHERE IFNULL(c.availability_status, 1) = 1 AND u.is_active = 1", me);
            model.TotalAppointments = await CountRows(connection, "SELECT COUNT(*) FROM appointments a WHERE 1 = 1" + onlyMine, me);
            model.PendingAppointments = await CountRows(connection, "SELECT COUNT(*) FROM appointments a WHERE IFNULL(a.status, 'Pending') = 'Pending'" + onlyMine, me);
            model.TodayAppointments = await CountRows(connection, "SELECT COUNT(*) FROM appointments a WHERE a.appointment_date = CURDATE()" + onlyMine, me);
            model.ConfirmedAppointments = await CountRows(connection, "SELECT COUNT(*) FROM appointments a WHERE a.status = 'Confirmed'" + onlyMine, me);
            model.NotesToWrite = await CountRows(connection,
                "SELECT COUNT(*) FROM counselling_sessions cs WHERE cs.counsellor_id = @me", me);


            string query = @"SELECT a.appointment_id, a.appointment_date, a.appointment_time,
                                    IFNULL(a.status, 'Pending') AS status,
                                    CONCAT(s.first_name, ' ', s.last_name) AS student_name,
                                    CONCAT(c.first_name, ' ', c.last_name) AS counsellor_name
                             FROM appointments a
                             JOIN students s ON a.student_id = s.student_id
                             JOIN counsellors c ON a.counsellor_id = c.counsellor_id
                             WHERE IFNULL(a.status, 'Pending') IN ('Pending', 'Confirmed')
                               AND a.appointment_date >= CURDATE()" + onlyMine + @"
                             ORDER BY a.appointment_date, a.appointment_time
                             LIMIT 5";

            using var command = new MySqlCommand(query, connection);
            command.Parameters.AddWithValue("@me", me);
            using (var reader = await command.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    model.UpcomingAppointments.Add(new Appointment
                    {
                        AppointmentId = reader.GetInt32("appointment_id"),
                        AppointmentDate = reader.GetDateTime("appointment_date"),
                        AppointmentTime = (TimeSpan)reader["appointment_time"],
                        Status = reader.GetString("status"),
                        StudentName = reader.GetString("student_name"),
                        CounsellorName = reader.GetString("counsellor_name")
                    });
                }
            }

            if (User.IsInRole("Counsellor"))
            {
                string reminderQuery = @"SELECT a.appointment_id, a.appointment_date, a.appointment_time,
                                                IFNULL(a.status, 'Pending') AS status,
                                                CONCAT(s.first_name, ' ', s.last_name) AS student_name
                                         FROM appointments a
                                         JOIN students s ON s.student_id = a.student_id
                                         WHERE a.counsellor_id = @me
                                           AND IFNULL(a.status, 'Pending') IN ('Pending', 'Confirmed')
                                           AND a.appointment_date IN (CURDATE(), DATE_ADD(CURDATE(), INTERVAL 1 DAY))
                                         ORDER BY a.appointment_date, a.appointment_time";
                using var reminderCommand = new MySqlCommand(reminderQuery, connection);
                reminderCommand.Parameters.AddWithValue("@me", me);
                using var reminderReader = await reminderCommand.ExecuteReaderAsync();
                while (await reminderReader.ReadAsync())
                {
                    model.ReminderAppointments.Add(new Appointment
                    {
                        AppointmentId = reminderReader.GetInt32("appointment_id"),
                        AppointmentDate = reminderReader.GetDateTime("appointment_date"),
                        AppointmentTime = (TimeSpan)reminderReader["appointment_time"],
                        Status = reminderReader.GetString("status"),
                        StudentName = reminderReader.GetString("student_name")
                    });
                }
            }

            return View(model);
        }

        
        [Route("Home/StatusCode")]
        public IActionResult StatusCodePage(int code)
        {
            ViewData["Code"] = code;
            return View("StatusCode");
        }

        
        public IActionResult Error()
        {
            return View();
        }

        
        private async Task<int> CountRows(MySqlConnection connection, string query, int me)
        {
            using var command = new MySqlCommand(query, connection);
            command.Parameters.AddWithValue("@me", me);
            return Convert.ToInt32(await command.ExecuteScalarAsync());
        }
    }
}
