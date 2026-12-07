```markdown
# ApiDropbox — Cloud File Storage & Synchronization Backend API

A RESTful ASP.NET Web API backend built for a Dropbox-inspired cloud file storage and synchronization system (Final Year Project). It handles user authentication, hierarchical folder and file management, trash/recovery workflows, activity logging, file sharing permissions, and FTP-backed storage integration.

---

## Features

- **Authentication & Profile Management** — User login, credential updates, and profile management (`AuthController`, `UpdateProfileDTO`, `ChangePasswordDTO`).
- **Folder Management** — Create, rename, move, list, and delete nested folder hierarchies (`FolderController`, `MoveFolderDTO`, `RenameFolderDTO`).
- **File Operations & Uploads** — Upload, organize, move, and manage files with empty file creation and FTP storage service integration (`FilesController`, `UploadController`, `FtpService.cs`, `CreateEmptyFileDto`, `MoveFileDTO`).
- **Trash & Recovery** — Soft-delete items to trash and restore or permanently remove them (`TrashController`, `MoveToTrashDTO`).
- **Sharing & Access Control** — Share folders with other users and manage folder access permissions (`ShareFolderController`, `UpdateFolderAccessDTO`).
- **Search, Starred & Activity Tracking** — Search across stored files/folders, bookmark important items, track connected devices, and log user actions (`SearchController`, `StarController`, `DevicesController`, `ActivityController`, `FeedbackDTO`).

---

## Tech Stack

- **Framework:** ASP.NET Web API (.NET Framework)
- **Language:** C#
- **ORM & Data Access:** Entity Framework 6 (`Model1.edmx`, SQL Server / MsSQL)
- **Security:** `BCrypt.Net-Next` for password hashing
- **Storage Transport:** Custom FTP service layer (`FtpService.cs`)

---

## Project Structure

```text
ApiDropbox/
├── ApiDropbox.sln                  # Visual Studio Solution file
└── ApiDropbox/
    ├── App_Start/                  # WebApiConfig, RouteConfig, FilterConfig, BundleConfig
    ├── Controllers/
    │   ├── auth/                   # AuthController
    │   └── other/                  # Files, Folder, Upload, Trash, ShareFolder, Search, Star, Devices, Activity
    ├── Models/                     # Entity Framework EDMX data models & DTOs
    ├── Service/                    # FtpService and backend business logic
    ├── Web.config                  # Connection strings and application settings
    └── packages.config             # NuGet package dependencies

```

---

## Getting Started

### Prerequisites

* Visual Studio 2022 (with ASP.NET and web development workload)
* .NET Framework SDK matching the target framework in `Web.config`
* SQL Server / LocalDB instance
* An accessible FTP server (if using remote FTP file storage)

### Setup & Run

1. **Clone the repository:**
```bash
git clone [https://github.com/AhtashamAhmad0/api-dropbox-fyp.git](https://github.com/AhtashamAhmad0/api-dropbox-fyp.git)
cd api-dropbox-fyp

```


2. **Open the solution:**
Open `ApiDropbox.sln` in Visual Studio 2022.
3. **Restore NuGet packages:**
Right-click the solution in Solution Explorer and select **Restore NuGet Packages** (for EntityFramework, BCrypt.Net-Next, etc.).
4. **Configure database & storage:**
Update the Entity Framework connection string and any FTP/app settings in `ApiDropbox/Web.config`.
5. **Build & Run:**
Press `F5` or click **Start** in Visual Studio to launch the API locally on IIS Express / Local IIS.

---



```

```

```
