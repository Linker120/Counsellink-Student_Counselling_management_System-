using System;
using System.Threading.Tasks;
using MySql.Data.MySqlClient;

namespace CounselLinkWeb.Data
{
    public class AuditLogger
    {
        public async Task LogAsync(MySqlConnection connection, int userId, string action)
        {
            using var command = new MySqlCommand(
                "INSERT INTO audit_logs (user_id, action_performed) VALUES (@userId, @action)", connection);
            command.Parameters.AddWithValue("@userId", userId);
            command.Parameters.AddWithValue("@action", action);
            await command.ExecuteNonQueryAsync();
        }

        public int CurrentUserId(System.Security.Claims.ClaimsPrincipal user)
        {
            string value = user.FindFirst("UserId")?.Value;
            return int.TryParse(value, out int userId) ? userId : 0;
        }
    }
}
