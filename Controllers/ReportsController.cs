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
    public class ReportsController : Controller
    {
        private readonly DbConnectionFactory _connectionFactory;

        public ReportsController(DbConnectionFactory connectionFactory)
        {
            _connectionFactory = connectionFactory;
        }

        
        public async Task<IActionResult> Index(DateTime? dateFrom, DateTime? dateTo)
        {
            
            DateTime from = dateFrom ?? new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            DateTime to = dateTo ?? from.AddMonths(1).AddDays(-1);

            if (to < from)
            {
                TempData["Error"] = "The 'To' date cannot be before the 'From' date.";
                to = from;
            }

            
            ViewBag.ByStatus = await RunReport(
                @"SELECT IFNULL(status, 'Pending') AS label, COUNT(*) AS total
                  FROM appointments
                  WHERE appointment_date BETWEEN @from AND @to
                  GROUP BY IFNULL(status, 'Pending')
                  ORDER BY total DESC", from, to);

            
            ViewBag.ByCounsellor = await RunReport(
                @"SELECT CONCAT(c.first_name, ' ', c.last_name) AS label, COUNT(a.appointment_id) AS total
                  FROM counsellors c
                  LEFT JOIN appointments a ON a.counsellor_id = c.counsellor_id
                       AND a.status = 'Completed'
                       AND a.appointment_date BETWEEN @from AND @to
                  GROUP BY c.counsellor_id, c.first_name, c.last_name
                  ORDER BY total DESC, label", from, to);

            
            ViewBag.ByIssueType = await RunReport(
                @"SELECT cs.issue_type AS label, COUNT(*) AS total
                  FROM counselling_sessions cs
                  JOIN appointments a ON cs.appointment_id = a.appointment_id
                  WHERE a.appointment_date BETWEEN @from AND @to
                  GROUP BY cs.issue_type
                  ORDER BY total DESC", from, to);

            
            ViewBag.ByMonth = await RunReport(
                @"SELECT DATE_FORMAT(appointment_date, '%Y-%m') AS label, COUNT(*) AS total
                  FROM appointments
                  WHERE appointment_date BETWEEN @from AND @to
                  GROUP BY DATE_FORMAT(appointment_date, '%Y-%m')
                  ORDER BY label", from, to);

            ViewData["DateFrom"] = from.ToString("yyyy-MM-dd");
            ViewData["DateTo"] = to.ToString("yyyy-MM-dd");
            return View();
        }

        
        private async Task<List<ReportRow>> RunReport(string query, DateTime from, DateTime to)
        {
            var rows = new List<ReportRow>();

            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();

            using var command = new MySqlCommand(query, connection);
            command.Parameters.AddWithValue("@from", from.Date);
            command.Parameters.AddWithValue("@to", to.Date);

            using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                var row = new ReportRow();
                row.Label = reader.GetString("label");
                row.Count = Convert.ToInt32(reader["total"]);
                rows.Add(row);
            }
            return rows;
        }
    }
}
