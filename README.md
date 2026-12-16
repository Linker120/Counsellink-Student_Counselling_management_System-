<div align="center">

# CounselLink

### Student Counselling Management System

A role-based web application for coordinating student counselling, appointments, counsellor availability, and follow-up care.

[Getting started](#getting-started) · [Features](#features) · [Technology](#technology)

</div>

---

## Application preview

Screenshots provided for the project:

<table>
  <tr>
    <td align="center" width="50%"><img src="docs/images/login.png" alt="CounselLink login screen" width="100%"><br><strong>Login</strong></td>
    <td align="center" width="50%"><img src="docs/images/student%20register.png" alt="Student account registration form" width="100%"><br><strong>Student registration</strong></td>
  </tr>
  <tr>
    <td align="center" width="50%"><img src="docs/images/admin%20dashboard.png" alt="Administrator dashboard with appointment overview" width="100%"><br><strong>Administrator dashboard</strong></td>
    <td align="center" width="50%"><img src="docs/images/Report%20(2).png" alt="Appointment and counselling reports" width="100%"><br><strong>Reports</strong></td>
  </tr>
  <tr>
    <td align="center" width="50%"><img src="docs/images/counsellor.png" alt="Counsellor dashboard and appointment reminders" width="100%"><br><strong>Counsellor dashboard</strong></td>
    <td align="center" width="50%"><img src="docs/images/student.png" alt="Student dashboard and upcoming appointments" width="100%"><br><strong>Student dashboard</strong></td>
  </tr>
</table>

## Overview

CounselLink helps a school counselling office manage student and counsellor records, schedule appointments, document sessions, and coordinate follow-up. The interface and available actions are tailored to each user's role.

## Features

- **Role-based access** for administrators, counsellors, and students.
- **Student accounts and records**, including student self-registration and administrator-managed records.
- **Counsellor management and availability**, with working hours used when scheduling appointments.
- **Appointment scheduling and management**, including status updates and cancellation.
- **Counselling session notes** and counsellor follow-up tasks.
- **Administrative reporting** with charts for appointments, counsellors, and session issue types.
- **Administrator database backup** download in SQL format.
- **Authentication safeguards**, including salted password hashing and temporary lockout after repeated unsuccessful sign-in attempts.

## Technology

- ASP.NET Core MVC on .NET 10
- C# and Razor views
- MySQL, accessed through `MySql.Data`
- Bootstrap, jQuery, and Chart.js

## Getting started

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- A running MySQL server and a database provisioned with the schema expected by the application

> **Database setup:** The repository does not include SQL schema creation scripts or migrations. Before running the app, provision the application database and required tables using your project’s approved schema. The application uses tables including `app_users`, `students`, `counsellors`, `appointments`, `counsellor_availability`, `counselling_sessions`, `follow_ups`, and `audit_logs`.

### 1. Clone the repository

```bash
git clone https://github.com/Linker120/Counsellink-Student_Counselling_management_System-.git
cd Counsellink-Student_Counselling_management_System-
```

### 2. Configure the database connection

The default connection string in `appsettings.json` is for local development. Set `ConnectionStrings__DefaultConnection` to your own MySQL connection string instead of committing credentials to the repository.

**PowerShell:**

```powershell
$env:ConnectionStrings__DefaultConnection = "Server=localhost;Port=3306;Database=counsellink_db;User ID=YOUR_USER;Password=YOUR_PASSWORD;SslMode=Preferred;"
```

**macOS / Linux:**

```bash
export ConnectionStrings__DefaultConnection='Server=localhost;Port=3306;Database=counsellink_db;User ID=YOUR_USER;Password=YOUR_PASSWORD;SslMode=Preferred;'
```

Replace the sample database, username, and password with values appropriate for your environment. Keep real credentials out of source control.

### 3. Restore and run

```bash
dotnet restore
dotnet run --launch-profile https
```

Open the HTTPS URL printed by the application (the included launch profile uses `https://localhost:7261`). The HTTP profile is also available at `http://localhost:5203`.

Students can create an account from the login page. Administrator and counsellor accounts must be provisioned by an administrator in the configured database.

## Repository structure

```text
Controllers/    MVC controllers and application workflows
Data/           Database connection, password hashing, and audit logging
Models/         Domain models and view models
Views/          Razor pages
wwwroot/        Stylesheets, scripts, and frontend libraries
docs/images/    README application screenshots
```

## Security and deployment

Counselling records and session notes can contain sensitive personal information. Use appropriately restricted database credentials, configure secrets through your deployment environment or secret manager, and serve the application over HTTPS. Review your institution's retention, access-control, and backup requirements before using real student data.

## License

No license is currently specified in this repository. Contact the project owner before redistributing or reusing the code.

THANKS FOR VISITING MY REPOSITORY
---

