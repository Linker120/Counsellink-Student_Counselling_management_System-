using System;
using System.Data.Common;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MySql.Data.MySqlClient;
using CounselLinkWeb.Data;

namespace CounselLinkWeb.Controllers
{
    [Authorize(Roles = "Administrator")]
    public class BackupController : Controller
    {
        private readonly DbConnectionFactory _connectionFactory;
        private readonly AuditLogger _auditLogger;

        private static readonly string[] Tables =
        {
            "app_users", "students", "counsellors", "appointments",
            "counsellor_availability", "counselling_sessions", "follow_ups", "audit_logs"
        };

        public BackupController(DbConnectionFactory connectionFactory, AuditLogger auditLogger)
        {
            _connectionFactory = connectionFactory;
            _auditLogger = auditLogger;
        }

        [HttpGet]
        public IActionResult Index()
        {
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Download()
        {
            var sql = new StringBuilder();
            sql.AppendLine("SET FOREIGN_KEY_CHECKS=0;");

            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync();

            foreach (string table in Tables)
            {
                sql.AppendLine();
                sql.Append("-- Table: ").AppendLine(table);

                using var createCommand = new MySqlCommand("SHOW CREATE TABLE " + table, connection);
                using var createReader = await createCommand.ExecuteReaderAsync();
                if (await createReader.ReadAsync())
                {
                    sql.AppendLine(Convert.ToString(createReader[1]) + ";");
                }
                await createReader.CloseAsync();

                using var selectCommand = new MySqlCommand("SELECT * FROM " + table, connection);
                using var reader = await selectCommand.ExecuteReaderAsync();
                var columnNames = new string[reader.FieldCount];
                for (int i = 0; i < reader.FieldCount; i++)
                {
                    columnNames[i] = EscapeIdentifier(reader.GetName(i));
                }

                while (await reader.ReadAsync())
                {
                    var values = new string[columnNames.Length];
                    for (int i = 0; i < columnNames.Length; i++)
                    {
                        values[i] = SqlValue(reader[i], reader.GetFieldType(i));
                    }

                    sql.Append("INSERT INTO ").Append(table).Append(" (");
                    sql.Append(string.Join(", ", columnNames));
                    sql.Append(") VALUES (");
                    sql.Append(string.Join(", ", values));
                    sql.AppendLine(");");
                }
            }

            sql.AppendLine();
            sql.AppendLine("SET FOREIGN_KEY_CHECKS=1;");

            int userId = _auditLogger.CurrentUserId(User);
            await _auditLogger.LogAsync(connection, userId, "Downloaded database backup");

            string fileName = "counsellink_backup_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".sql";
            return File(Encoding.UTF8.GetBytes(sql.ToString()), "application/sql; charset=utf-8", fileName);
        }

        private static string SqlValue(object value, Type fieldType)
        {
            if (value == null || value == DBNull.Value)
            {
                return "NULL";
            }
            if (value is bool boolValue)
            {
                return boolValue ? "1" : "0";
            }
            if (value is byte[] bytes)
            {
                return "0x" + Convert.ToHexString(bytes);
            }
            if (value is sbyte || value is byte || value is short || value is ushort ||
                value is int || value is uint || value is long || value is ulong ||
                value is float || value is double || value is decimal)
            {
                return Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture);
            }
            if (value is DateTime dateValue)
            {
                return "'" + dateValue.ToString("yyyy-MM-dd HH:mm:ss") + "'";
            }
            if (value is TimeSpan timeValue)
            {
                return "'" + timeValue.ToString(@"hh\:mm\:ss") + "'";
            }

            return "'" + MySqlHelper.EscapeString(Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture)) + "'";
        }

        private static string EscapeIdentifier(string name)
        {
            return "`" + name.Replace("`", "``") + "`";
        }
    }
}
