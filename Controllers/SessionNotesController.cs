using System;
using System.Collections.Generic;
using System.Data;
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
    public class SessionNotesController : Controller
    {
        private readonly DbConnectionFactory _connectionFactory;
        private readonly AuditLogger _auditLogger;

        private const string SelectNotes = @"
            SELECT cs.session_id, cs.appointment_id, cs.counsellor_id, cs.issue_type,
                   cs.note_content, IFNULL(cs.recommendation, '') AS recommendation,
                   a.student_id,
                   IFNULL(cs.updated_at, cs.created_at) AS updated_at,
                   CONCAT(s.first_name, ' ', s.last_name) AS student_name,
                   a.appointment_date
            FROM counselling_sessions cs
            JOIN appointments a ON cs.appointment_id = a.appointment_id
            JOIN students s ON a.student_id = s.student_id";

        public SessionNotesController(DbConnectionFactory connectionFactory, AuditLogger auditLogger)
        {
            _connectionFactory = connectionFactory;
            _auditLogger = auditLogger;
        }

        
        public async Task<IActionResult> Index()
        {
            var notes = new List<SessionNote>();
            var waiting = new List<Appointment>();

            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();

            using (var command = new MySqlCommand(SelectNotes + " WHERE cs.counsellor_id = @me ORDER BY a.appointment_date DESC", connection))
            {
                command.Parameters.AddWithValue("@me", MyCounsellorId());
                using var reader = await command.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    notes.Add(ReadNote(reader));
                }
            }

            
            string query = @"SELECT a.appointment_id, a.appointment_date, a.appointment_time,
                                    CONCAT(s.first_name, ' ', s.last_name) AS student_name
                             FROM appointments a
                             JOIN students s ON a.student_id = s.student_id
                             WHERE a.counsellor_id = @me AND a.status = 'Completed'
                               AND a.appointment_id NOT IN (SELECT appointment_id FROM counselling_sessions)
                             ORDER BY a.appointment_date DESC";
            using (var command = new MySqlCommand(query, connection))
            {
                command.Parameters.AddWithValue("@me", MyCounsellorId());
                using var reader = await command.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    waiting.Add(new Appointment
                    {
                        AppointmentId = reader.GetInt32("appointment_id"),
                        AppointmentDate = reader.GetDateTime("appointment_date"),
                        AppointmentTime = (TimeSpan)reader["appointment_time"],
                        StudentName = reader.GetString("student_name")
                    });
                }
            }

            ViewBag.Waiting = waiting;
            return View(notes);
        }

        
        public async Task<IActionResult> Details(int id)
        {
            SessionNote note = await GetNoteById(id);
            if (note == null)
            {
                return NotFound();
            }
            if (note.CounsellorId != MyCounsellorId())
            {
                return Forbid();      
            }
            using var auditConnection = _connectionFactory.CreateConnection();
            await auditConnection.OpenAsync();
            await _auditLogger.LogAsync(auditConnection, _auditLogger.CurrentUserId(User), "Viewed session note #" + id);
            return View(note);
        }

        
        
        [HttpGet]
        public async Task<IActionResult> Create(int appointmentId)
        {
            var note = new SessionNote();
            note.AppointmentId = appointmentId;

            string problem = await CheckAppointment(note);
            if (problem != null)
            {
                TempData["Error"] = problem;
                return RedirectToAction("Index");
            }
            await LoadPreviousNotes(note);
            return View(note);
        }

        
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(SessionNote note)
        {
            string problem = await CheckAppointment(note);
            if (problem != null)
            {
                TempData["Error"] = problem;
                return RedirectToAction("Index");
            }

            if (!ModelState.IsValid)
            {
                await LoadPreviousNotes(note);
                return View(note);
            }

            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();

            string query = @"INSERT INTO counselling_sessions
                                (appointment_id, counsellor_id, issue_type, note_content, recommendation)
                             VALUES (@appointmentId, @me, @issueType, @notes, @recommendation)";

            using var command = new MySqlCommand(query, connection);
            command.Parameters.AddWithValue("@appointmentId", note.AppointmentId);
            command.Parameters.AddWithValue("@me", MyCounsellorId());
            command.Parameters.AddWithValue("@issueType", note.IssueType);
            command.Parameters.AddWithValue("@notes", note.NoteContent);
            command.Parameters.AddWithValue("@recommendation", note.Recommendation);
            await command.ExecuteNonQueryAsync();
            int sessionId = Convert.ToInt32(await new MySqlCommand("SELECT LAST_INSERT_ID()", connection).ExecuteScalarAsync());
            await _auditLogger.LogAsync(connection, _auditLogger.CurrentUserId(User), "Created session note #" + sessionId);

            TempData["Success"] = "The session note was saved.";
            return RedirectToAction("Index");
        }

        
        
        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            SessionNote note = await GetNoteById(id);
            if (note == null)
            {
                return NotFound();
            }
            if (note.CounsellorId != MyCounsellorId())
            {
                return Forbid();
            }
            return View(note);
        }

        
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, SessionNote note)
        {
            SessionNote oldNote = await GetNoteById(id);
            if (oldNote == null)
            {
                return NotFound();
            }
            if (oldNote.CounsellorId != MyCounsellorId())
            {
                return Forbid();
            }

            if (!ModelState.IsValid)
            {
                note.SessionId = id;
                note.AppointmentId = oldNote.AppointmentId;
                note.StudentName = oldNote.StudentName;
                note.AppointmentDate = oldNote.AppointmentDate;
                return View(note);
            }

            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();

            string query = @"UPDATE counselling_sessions SET
                                issue_type = @issueType,
                                note_content = @notes,
                                recommendation = @recommendation
                             WHERE session_id = @id AND counsellor_id = @me";

            using var command = new MySqlCommand(query, connection);
            command.Parameters.AddWithValue("@issueType", note.IssueType);
            command.Parameters.AddWithValue("@notes", note.NoteContent);
            command.Parameters.AddWithValue("@recommendation", note.Recommendation);
            command.Parameters.AddWithValue("@id", id);
            command.Parameters.AddWithValue("@me", MyCounsellorId());
            await command.ExecuteNonQueryAsync();
            await _auditLogger.LogAsync(connection, _auditLogger.CurrentUserId(User), "Edited session note #" + id);

            TempData["Success"] = "The session note was updated.";
            return RedirectToAction("Details", new { id = id });
        }

        

        
        
        private async Task<string> CheckAppointment(SessionNote note)
        {
            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();

            string query = @"SELECT a.counsellor_id, a.student_id, IFNULL(a.status, 'Pending') AS status, a.appointment_date,
                                    CONCAT(s.first_name, ' ', s.last_name) AS student_name,
                                    (SELECT COUNT(*) FROM counselling_sessions cs WHERE cs.appointment_id = a.appointment_id) AS note_count
                             FROM appointments a
                             JOIN students s ON a.student_id = s.student_id
                             WHERE a.appointment_id = @id";

            using var command = new MySqlCommand(query, connection);
            command.Parameters.AddWithValue("@id", note.AppointmentId);
            using var reader = await command.ExecuteReaderAsync();

            if (!await reader.ReadAsync())
            {
                return "This appointment does not exist.";
            }
            if (reader.GetInt32("counsellor_id") != MyCounsellorId())
            {
                return "You can only write notes for your own appointments.";
            }
            if (reader.GetString("status") != "Completed")
            {
                return "A session note can only be written after the appointment is marked as Completed.";
            }
            if (reader.GetInt32("note_count") > 0)
            {
                return "This appointment already has a session note.";
            }

            note.StudentId = reader.GetInt32("student_id");
            note.StudentName = reader.GetString("student_name");
            note.AppointmentDate = reader.GetDateTime("appointment_date");
            return null;
        }

        private async Task LoadPreviousNotes(SessionNote note)
        {
            note.PreviousNotes = new List<SessionNote>();

            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();

            string query = @"
                SELECT cs.session_id, cs.appointment_id, cs.counsellor_id, cs.issue_type,
                       cs.note_content, IFNULL(cs.recommendation, '') AS recommendation,
                       IFNULL(cs.updated_at, cs.created_at) AS updated_at,
                       a.appointment_date
                FROM counselling_sessions cs
                JOIN appointments a ON cs.appointment_id = a.appointment_id
                WHERE a.student_id = @studentId AND cs.counsellor_id = @me
                ORDER BY a.appointment_date DESC, cs.session_id DESC";

            using var command = new MySqlCommand(query, connection);
            command.Parameters.AddWithValue("@studentId", note.StudentId);
            command.Parameters.AddWithValue("@me", MyCounsellorId());
            using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                note.PreviousNotes.Add(new SessionNote
                {
                    SessionId = reader.GetInt32("session_id"),
                    AppointmentId = reader.GetInt32("appointment_id"),
                    CounsellorId = reader.GetInt32("counsellor_id"),
                    StudentId = note.StudentId,
                    IssueType = reader.GetString("issue_type"),
                    NoteContent = reader.GetString("note_content"),
                    Recommendation = reader.GetString("recommendation"),
                    UpdatedAt = reader.GetDateTime("updated_at"),
                    AppointmentDate = reader.GetDateTime("appointment_date")
                });
            }
        }

        private async Task<SessionNote> GetNoteById(int id)
        {
            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();

            using var command = new MySqlCommand(SelectNotes + " WHERE cs.session_id = @id", connection);
            command.Parameters.AddWithValue("@id", id);
            using var reader = await command.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                return ReadNote(reader);
            }
            return null;
        }

        private SessionNote ReadNote(DbDataReader reader)
        {
            var note = new SessionNote();
            note.SessionId = reader.GetInt32("session_id");
            note.AppointmentId = reader.GetInt32("appointment_id");
            note.CounsellorId = reader.GetInt32("counsellor_id");
            note.StudentId = reader.GetInt32("student_id");
            note.IssueType = reader.GetString("issue_type");
            note.NoteContent = reader.GetString("note_content");
            note.Recommendation = reader.GetString("recommendation");
            note.UpdatedAt = reader.GetDateTime("updated_at");
            note.StudentName = reader.GetString("student_name");
            note.AppointmentDate = reader.GetDateTime("appointment_date");
            return note;
        }

        
        private int MyCounsellorId()
        {
            return Convert.ToInt32(User.FindFirst("CounsellorId")?.Value);
        }
    }
}
