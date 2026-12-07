using ApiDropbox.Models.DTOs;
using ApiDropbox.Service;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using System.Web;
using System.Web.Http;
//using static System.Net.WebRequestMethods;

namespace ApiDropbox.Controllers.Upload
{
    [RoutePrefix("api/file")]
    public class UploadController : ApiController
    {
        DropboxDBEntities db =new DropboxDBEntities();
       FtpService ftp= new FtpService();
        // POST api/file/upload
        [HttpPost]
        [Route("upload")]
        public async Task<IHttpActionResult> UploadFile()
        {
            var request = HttpContext.Current.Request;

            if (request.Files.Count == 0)
                return BadRequest("No file uploaded");

            var file = request.Files[0];
            string uploader_id = request.Form["uploader_id"];
            string folder_id = request.Form["folder_id"];

            string originalName = Path.GetFileName(file.FileName);
            string extension = Path.GetExtension(originalName);

            string tempPath = HttpContext.Current.Server.MapPath("~/temp/");
            Directory.CreateDirectory(tempPath);

            string localPath = Path.Combine(tempPath, originalName);
            file.SaveAs(localPath);

            file newFile = new file();
            newFile.name = originalName;
            newFile.type = extension;
            newFile.path = "";
            newFile.uploader_id = int.Parse(uploader_id);
            newFile.folder_id = string.IsNullOrEmpty(folder_id) ? (int?)null : int.Parse(folder_id);

            db.files.Add(newFile);
            db.SaveChanges();

            int fileId = newFile.file_id;
            string storedFileName = $"f_{fileId}{extension}";

            string ftpFolder = "";

            if (newFile.folder_id != null)
            {
                ftpFolder = $"folder_{newFile.folder_id}";
                ftp.EnsureDirectory(ftpFolder);
            }

            string ftpPath = string.IsNullOrEmpty(ftpFolder)
                ? storedFileName
                : ftpFolder + "/" + storedFileName;

            ftp.UploadFile(localPath, ftpPath);

            newFile.path = ftpPath;
            db.SaveChanges();

            File.Delete(localPath);

            // ── Notify all users this folder is shared with ──────────────
            // If the file was uploaded inside a folder, find everyone that
            // folder is shared with and log a "folder_edit" activity for each.
            // Wrapped in try/catch so a logging failure never breaks the upload.
            if (newFile.folder_id.HasValue)
            {
                try
                {
                    int uploaderId = int.Parse(uploader_id);
                    int fId = newFile.folder_id.Value;

                    // Get folder (to access owner)
                    var folder = db.folders.FirstOrDefault(f => f.folder_id == fId);

                    // Get shared users
                    var sharedUserIds = db.folder_shares
                        .Where(x => x.folder_id == fId)
                        .Select(x => x.shared_to)
                        .ToList();

                    // Build final notification list
                    var usersToNotify = sharedUserIds
                        .Where(id => id != uploaderId) // ❌ exclude uploader
                        .ToList();

                    // ✅ ADD OWNER (THIS FIXES YOUR ISSUE)
                    if (folder != null && folder.owner_id != uploaderId)
                    {
                        usersToNotify.Add(folder.owner_id);
                    }

                    // Remove duplicates (important)
                    usersToNotify = usersToNotify.Distinct().ToList();

                    // Create activity logs
                    foreach (var recipientId in usersToNotify)
                    {
                        var activity = new activity
                        {
                            user_id = recipientId,
                            actor_id = uploaderId,
                            action = "folder_edit",
                            entity_type = "folder",
                            entity_id = fId,
                            description = $"uploaded a file \"{originalName}\" in a shared folder",
                            permission = null,
                            created_at = DateTime.Now
                        };
                        db.activities.Add(activity);
                    }

                    // Save once
                    if (usersToNotify.Any())
                        db.SaveChanges();
                }
                catch { /* activity logging must never break the upload */ }
            }
            //  ─────────────────────────────────────────────────────────────
            return Ok(new
            {
                success = true,
                message = "File uploaded successfully",
                file_id = fileId,
                path = ftpPath
            });
        }

        //[HttpPost]
        //[Route("upload")]
        //public async Task<IHttpActionResult> UploadFile()
        //{
        //    try
        //    {
        //        var request = HttpContext.Current.Request;

        //        if (request.Files.Count == 0)
        //            return BadRequest("No file uploaded");

        //        var file = request.Files[0];

        //        if (file == null)
        //            return BadRequest("No file received");

        //        // ✅ NO ContentLength check — allows files of any size including 0 bytes

        //        string uploader_id = request.Form["uploader_id"];
        //        string folder_id = request.Form["folder_id"];

        //        if (string.IsNullOrEmpty(uploader_id))
        //            return BadRequest("uploader_id is required");

        //        string originalName = Path.GetFileName(file.FileName);
        //        string extension = Path.GetExtension(originalName).ToLower();

        //        if (string.IsNullOrEmpty(extension))
        //            return BadRequest("File has no extension");

        //        // ── Step 1: Save to temp ──────────────────────────────────────────
        //        string tempPath = HttpContext.Current.Server.MapPath("~/temp/");
        //        Directory.CreateDirectory(tempPath);

        //        string tempFileName = Guid.NewGuid() + extension;
        //        string localPath = Path.Combine(tempPath, tempFileName);

        //        // ✅ Single save — no manual stream copy needed
        //        file.SaveAs(localPath);

        //        var savedInfo = new FileInfo(localPath);
        //        if (!savedInfo.Exists)
        //            return BadRequest("File could not be saved to temp folder");

        //        long realSize = savedInfo.Length; // ✅ Read size from saved file

        //        // ── Step 3: Save DB record ────────────────────────────────────────
        //        file newFile = new file();
        //        newFile.name = originalName;
        //        newFile.type = extension;
        //        newFile.path = "";
        //        newFile.uploader_id = int.Parse(uploader_id);
        //        newFile.folder_id = string.IsNullOrEmpty(folder_id) ? (int?)null : int.Parse(folder_id);
        //        newFile.file_size = realSize; // ✅ Set once, correctly

        //        db.files.Add(newFile);
        //        db.SaveChanges();

        //        // ── Step 4: Build FTP path ────────────────────────────────────────
        //        int fileId = newFile.file_id;
        //        string storedFileName = $"f_{fileId}{extension}";

        //        string ftpFolder = "";
        //        if (newFile.folder_id != null)
        //        {
        //            ftpFolder = $"folder_{newFile.folder_id}";
        //            ftp.EnsureDirectory(ftpFolder);
        //        }

        //        string ftpPath = string.IsNullOrEmpty(ftpFolder)
        //            ? storedFileName
        //            : ftpFolder + "/" + storedFileName;

        //        // ── Step 5: Upload to FTP ─────────────────────────────────────────
        //        try
        //        {
        //            ftp.UploadFile(localPath, ftpPath);

        //        }
        //        catch (Exception ftpEx)
        //        {
        //            db.files.Remove(newFile);
        //            db.SaveChanges();
        //            if (System.IO.File.Exists(localPath))
        //                System.IO.File.Delete(localPath);

        //            return Content(HttpStatusCode.InternalServerError, new
        //            {
        //                success = false,
        //                message = "FTP upload failed: " + ftpEx.Message
        //            });
        //        }

        //        // ── Step 6: Update path in DB ─────────────────────────────────────
        //        newFile.path = ftpPath;
        //        db.SaveChanges();

        //        // ── Step 7: Clean up temp file ────────────────────────────────────
        //        if (System.IO.File.Exists(localPath))
        //            System.IO.File.Delete(localPath);

        //        // ── Step 8: Activity logging for shared folders ───────────────────
        //        if (newFile.folder_id.HasValue)
        //        {
        //            try
        //            {
        //                int uploaderId = int.Parse(uploader_id);
        //                int fId = newFile.folder_id.Value;

        //                var folder = db.folders.FirstOrDefault(f => f.folder_id == fId);

        //                var sharedUserIds = db.folder_shares
        //                    .Where(x => x.folder_id == fId)
        //                    .Select(x => x.shared_to)
        //                    .ToList();

        //                var usersToNotify = sharedUserIds
        //                    .Where(id => id != uploaderId)
        //                    .ToList();

        //                if (folder != null && folder.owner_id != uploaderId)
        //                    usersToNotify.Add(folder.owner_id);

        //                usersToNotify = usersToNotify.Distinct().ToList();

        //                foreach (var recipientId in usersToNotify)
        //                {
        //                    db.activities.Add(new activity
        //                    {
        //                        user_id = recipientId,
        //                        actor_id = uploaderId,
        //                        action = "folder_edit",
        //                        entity_type = "folder",
        //                        entity_id = fId,
        //                        description = $"uploaded \"{originalName}\" in a shared folder",
        //                        permission = null,
        //                        created_at = DateTime.Now
        //                    });
        //                }

        //                if (usersToNotify.Any())
        //                    db.SaveChanges();
        //            }
        //            catch { }
        //        }

        //        // ── Step 9: Return success ────────────────────────────────────────
        //        return Ok(new
        //        {
        //            success = true,
        //            message = "File uploaded successfully",
        //            file_id = fileId,
        //            path = ftpPath
        //        });
        //    }
        //    catch (Exception ex)
        //    {
        //        return Content(HttpStatusCode.InternalServerError, new
        //        {
        //            success = false,
        //            message = ex.Message
        //        });
        //    }
        //}

        // GET api/file/files
        [HttpGet]
        [Route("files")]
        public IHttpActionResult ListFiles()
        {
            // Sirf zaroori data select karen
            var filesList = db.files.Select(f => new {
                f.file_id,
                f.name,
                f.type,
                f.path,
                f.uploader_id,
                f.folder_id
            }).ToList();

            return Ok(new { success = true, files = filesList });
        }
        // GET api/file/user/5
        [HttpGet]
        [Route("user/{userId}")]
        public IHttpActionResult GetFilesByUser(int userId)
        {
            var userFiles = db.files
                .Where(f => f.uploader_id == userId)
                .Select(f => new
                {
                    f.file_id,
                    f.name,
                    f.type,
                    f.path,
                    f.uploader_id,
                    f.folder_id
                })
                .ToList();

            return Ok(new
            {
                success = true,
                user_id = userId,
                files = userFiles
            });
        }
        // ADD THIS METHOD inside your existing UploadController class
        // (inside ApiDropbox.Controllers.Upload namespace, same file as your other file endpoints)

        // GET api/file/folder/{folderId}
        // Returns ALL files inside a folder — regardless of who uploaded them.
        // This is needed so shared-folder members can see files uploaded by other users.
        [HttpGet]
        [Route("folder/{folderId}")]
        public IHttpActionResult GetFilesByFolder(int folderId)
        {
            var folderFiles = db.files
                .Where(f => f.folder_id == folderId)
                .Select(f => new
                {
                    f.file_id,
                    f.name,
                    f.type,
                    f.path,
                    f.uploader_id,
                    f.folder_id,
                    created_date = (DateTime?)f.created_at,  // cast so EF doesn't complain if nullable
                    created_time=(DateTime?)f.created_at
                })
                .ToList();

            return Ok(new
            {
                success = true,
                folder_id = folderId,
                files = folderFiles
            });
        }
        // POST api/file/create-empty
        [HttpPost]
        [Route("create-empty")]
        public IHttpActionResult CreateEmptyFile(CreateEmptyFileDto model)
        {
            try
            {
                if (model == null || string.IsNullOrWhiteSpace(model.name))
                {
                    return BadRequest("Invalid file data");
                }

                string extension = Path.GetExtension(model.name);

                // fallback extension
                if (string.IsNullOrEmpty(extension))
                {
                    switch (model.type)
                    {
                        case "docx":
                            extension = ".docx";
                            break;

                        case "xlsx":
                            extension = ".xlsx";
                            break;

                        case "pptx":
                            extension = ".pptx";
                            break;

                        default:
                            extension = ".txt";
                            break;
                    }
                }

                // create temp directory
                string tempPath = HttpContext.Current.Server.MapPath("~/temp/");
                Directory.CreateDirectory(tempPath);

                // temporary local file
                string tempFileName = Guid.NewGuid() + extension;
                string localPath = Path.Combine(tempPath, tempFileName);

                // create empty file
                System.IO.File.WriteAllBytes(localPath, new byte[0]);

                // save DB record
                file newFile = new file();
                newFile.name = model.name;
                newFile.type = extension;
                newFile.path = "";
                newFile.uploader_id = model.user_id;
                newFile.folder_id = model.folder_id;

                db.files.Add(newFile);
                db.SaveChanges();

                // generate stored name
                int fileId = newFile.file_id;
                string storedFileName = $"f_{fileId}{extension}";

                string ftpFolder = "";

                if (newFile.folder_id != null)
                {
                    ftpFolder = $"folder_{newFile.folder_id}";
                    ftp.EnsureDirectory(ftpFolder);
                }

                string ftpPath = string.IsNullOrEmpty(ftpFolder)
                    ? storedFileName
                    : ftpFolder + "/" + storedFileName;

                // upload empty file to FTP
                ftp.UploadFile(localPath, ftpPath);

                // update path
                newFile.path = ftpPath;
                db.SaveChanges();

                // delete temp
                System.IO.File.Delete(localPath);

                return Ok(new
                {
                    success = true,
                    message = "Empty file created successfully",
                    file_id = fileId,
                    path = ftpPath
                });
            }
            catch (Exception ex)
            {
                return Content(HttpStatusCode.InternalServerError, new
                {
                    success = false,
                    message = ex.Message
                });
            }
        }
        [HttpGet]
        [Route("preview-pptx/{fileId}")]
        public IHttpActionResult PreviewPptx(int fileId)
        {
            try
            {
                var fileRecord = db.files.FirstOrDefault(f => f.file_id == fileId);
                if (fileRecord == null)
                    return NotFound();

                string tempPath = HttpContext.Current.Server.MapPath("~/temp/");
                Directory.CreateDirectory(tempPath);

                string uniqueId = Guid.NewGuid().ToString();
                string tempInput = Path.Combine(tempPath, $"pptx_{fileId}_{uniqueId}.pptx");
                string tempOutputDir = Path.Combine(tempPath, $"pptx_out_{fileId}_{uniqueId}");
                Directory.CreateDirectory(tempOutputDir);

                ftp.DownloadFile(fileRecord.path, tempInput);

                string libreOfficePath = @"C:\Program Files\LibreOffice\program\soffice.exe";

                var process = new System.Diagnostics.Process();
                process.StartInfo.FileName = libreOfficePath;
                process.StartInfo.Arguments = $"--headless --convert-to png --outdir \"{tempOutputDir}\" \"{tempInput}\"";
                process.StartInfo.UseShellExecute = false;
                process.StartInfo.RedirectStandardOutput = true;
                process.StartInfo.RedirectStandardError = true;
                process.StartInfo.CreateNoWindow = true;
                process.Start();
                process.WaitForExit(60000);

                var imageFiles = Directory.GetFiles(tempOutputDir, "*.png")
                    .OrderBy(f => f)
                    .ToList();

                if (System.IO.File.Exists(tempInput))
                    System.IO.File.Delete(tempInput);

                if (imageFiles.Count == 0)
                {
                    if (Directory.Exists(tempOutputDir))
                        Directory.Delete(tempOutputDir, true);
                    return Content(HttpStatusCode.InternalServerError, new
                    {
                        success = false,
                        message = "Conversion failed - no slides generated"
                    });
                }

                var slides = imageFiles.Select((imgPath, index) => new
                {
                    slide = index + 1,
                    data = Convert.ToBase64String(System.IO.File.ReadAllBytes(imgPath))
                }).ToList();

                if (Directory.Exists(tempOutputDir))
                    Directory.Delete(tempOutputDir, true);

                return Ok(new { success = true, slides });
            }
            catch (Exception ex)
            {
                return Content(HttpStatusCode.InternalServerError, new
                {
                    success = false,
                    message = ex.Message
                });
            }
        }
        [HttpGet]
        [Route("test-libreoffice")]
        public IHttpActionResult TestLibreOffice()
        {
            try
            {
                string libreOfficePath = @"C:\Program Files\LibreOffice\program\soffice.exe";

                if (!System.IO.File.Exists(libreOfficePath))
                    return Ok(new { success = false, message = "LibreOffice NOT found at path" });

                string tempPath = HttpContext.Current.Server.MapPath("~/temp/");
                Directory.CreateDirectory(tempPath);

                var process = new System.Diagnostics.Process();
                process.StartInfo.FileName = libreOfficePath;
                process.StartInfo.Arguments = "--version";
                process.StartInfo.UseShellExecute = false;
                process.StartInfo.RedirectStandardOutput = true;
                process.StartInfo.RedirectStandardError = true;
                process.StartInfo.CreateNoWindow = true;
                process.Start();

                string output = process.StandardOutput.ReadToEnd();
                string error = process.StandardError.ReadToEnd();
                process.WaitForExit(10000);

                return Ok(new
                {
                    success = true,
                    output = output,
                    error = error,
                    exitCode = process.ExitCode
                });
            }
            catch (Exception ex)
            {
                return Ok(new { success = false, message = ex.Message });
            }
        }

    }
}
