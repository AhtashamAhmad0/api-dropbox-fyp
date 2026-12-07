// ============================================================
// FilesController
// GET    api/files/recent/{user_id}   → 20 most recent files
// GET    api/files/starred/{user_id}  → user's starred files
// GET    api/files/shared/{user_id}   → files shared with user
// PUT    api/files/rename             → rename file (logs activity)
// GET    api/files/download/{file_id} → stream file from FTP
// DELETE api/files/delete/{file_id}   → delete file (logs activity)
// PUT    api/files/move               → move file to another folder
// POST   api/files/copy               → copy file to another folder
// ============================================================

using ApiDropbox.Models;
using ApiDropbox.Models.DTOs;
using ApiDropbox.Service;
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using System.Web.Http;

namespace ApiDropbox.Controllers
{
    [RoutePrefix("api/files")]
    public class FilesController : ApiController
    {
        private readonly DropboxDBEntities db = new DropboxDBEntities();
        private readonly FtpService ftpService = new FtpService();

        // GET api/files/folder/{folder_id}
        // Returns ALL files in a folder regardless of who uploaded them.
        // Used by FolderDetailScreen so shared members see each other's uploads.
        [HttpGet]
        [Route("folder/{folder_id}")]
        public IHttpActionResult GetFilesByFolder(int folder_id)
        {
            var trashedFileIds = db.trash_items
     .Where(t => t.item_type == "file")
     .Select(t => t.original_id)
     .ToList();

            var files = db.files
                .Where(x => x.folder_id == folder_id
                 && !trashedFileIds.Contains(x.file_id))
                .OrderByDescending(x => x.file_id)
                .Select(x => new
                {
                    x.file_id,
                    x.name,
                    x.type,
                    x.path,
                    x.folder_id,
                    x.uploader_id,
                   x.created_at
                })
                .ToList();

            return Ok(new { success = true, files = files });
        }

        [HttpGet]
        [Route("recent/{user_id}")]
        public IHttpActionResult RecentFiles(int user_id)
        {
            var trashedFileIds = db.trash_items
    .Where(t => t.item_type == "file" && t.deleted_by == user_id)
    .Select(t => t.original_id)
    .ToList();
            var recent = db.files
                .Where(x => x.uploader_id == user_id && x.folder_id==null
                 && !trashedFileIds.Contains(x.file_id))
                .OrderByDescending(x => x.file_id)
                .Take(20)
                .Select(x => new
                {
                    x.file_id,
                    x.name,
                    x.type,
                    x.path,
                    x.folder_id,
                    x.uploader_id,
                    x.created_at
                })
                .ToList();

            return Ok(new { success = true, files = recent });
        }
        [HttpGet]
        [Route("countcheck")]
        public IHttpActionResult CountCheck() {
            var recent = db.users.Count();

            return Ok(new { success = true, users = recent });

        }
        

        [HttpGet]
        [Route("starred/{user_id}")]
        public IHttpActionResult StarredFiles(int user_id)
        {
            var starred = db.starred_files
                .Where(x => x.user_id == user_id)
                .OrderByDescending(x => x.id)
                .Select(x => new
                {
                    x.file.file_id,
                    x.file.name,
                    x.file.type,
                    x.file.path,
                    x.file.folder_id
                })
                .ToList();

            return Ok(new { success = true, files = starred });
        }

        [HttpGet]
        [Route("shared/{user_id}")]
        public IHttpActionResult SharedFiles(int user_id)
        {
            var shared = db.file_shares
                .Where(x => x.shared_to == user_id)
                .OrderByDescending(x => x.id)
                .Select(x => new
                {
                    x.file.file_id,
                    x.file.name,
                    x.file.type,
                    x.file.path,
                    x.file.folder_id,
                    x.shared_by,
                    x.can_view,
                    x.can_edit
                })
                .ToList();

            return Ok(new { success = true, files = shared });
        }

        // Rename file and log team activity for shared folder members
        [HttpPut]
        [Route("rename")]
        public IHttpActionResult RenameFile(RenameFileDTO dto)
        {
            if (dto == null || dto.file_id == 0 || string.IsNullOrEmpty(dto.new_name))
                return BadRequest("file_id and new_name required");

            var file = db.files.FirstOrDefault(x => x.file_id == dto.file_id);
            if (file == null) return NotFound();
            string oldName = file.name;
            file.name = dto.new_name;
            db.SaveChanges();

            // Log team activity so folder members get notified
            if (file.folder_id != null)
            {
                // Get folder name for description
                string folderName = db.folders
                    .Where(x => x.folder_id == file.folder_id)
                    .Select(x => x.name).FirstOrDefault() ?? "a folder";

                // Walk up to root shared folder, notify all members
                int notifyId = FindRootSharedFolder(file.folder_id.Value);
                NotifyMembers(
                    sharedFolderId: notifyId,
                    actorId: dto.user_id,
                    action: "file_rename",
                    entityType: "file",
                    entityId: file.file_id,
                    description: $"renamed file \"{oldName}\" to \"{dto.new_name}\" in \"{folderName}\""
                );

                db.SaveChanges();
            }

            return Ok(new { success = true, message = "File renamed successfully" });
        }

        // Stream file bytes from FTP server as download
        [HttpGet]
        [Route("download/{file_id}")]
        public async Task<HttpResponseMessage> DownloadFile(int file_id)
        {
            var file = db.files.FirstOrDefault(x => x.file_id == file_id);
            if (file == null)
                return Request.CreateResponse(HttpStatusCode.NotFound,
                    new { success = false, message = "File not found" });

            using (var ms = new MemoryStream())
            {
                ftpService.DownloadFileToStream(file.path, ms);
                ms.Position = 0;

                var response = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(ms.ToArray())
                };
                response.Content.Headers.ContentDisposition =
                    new ContentDispositionHeaderValue("attachment") { FileName = file.name };
                response.Content.Headers.ContentType =
                    new MediaTypeHeaderValue("application/octet-stream");

                return response;
            }
        }

        // Delete file from DB + FTP, then log activity for shared folder members
        [HttpDelete]
        [Route("delete/{file_id}")]
        public IHttpActionResult DeleteFile(int file_id, int user_id)
        {
            var file = db.files.FirstOrDefault(x => x.file_id == file_id);
            if (file == null) return NotFound();

            int? folderId = file.folder_id;
            string fileName = file.name;

            // Notify BEFORE removing — entity must exist for notification
            if (folderId != null)
            {
                string folderName = db.folders
                    .Where(x => x.folder_id == folderId)
                    .Select(x => x.name).FirstOrDefault() ?? "a folder";

                int notifyId = FindRootSharedFolder(folderId.Value);
                NotifyMembers(
                    sharedFolderId: notifyId,
                    actorId: user_id,
                    action: "file_delete",
                    entityType: "file",
                    entityId: file_id,
                    description: $"deleted file \"{fileName}\" in \"{folderName}\""
                );
                db.SaveChanges();
            }

            // Now remove from DB
            var stars = db.starred_files.Where(s => s.file_id == file_id).ToList();
            db.starred_files.RemoveRange(stars);
            var shares = db.file_shares.Where(s => s.file_id == file_id).ToList();
            db.file_shares.RemoveRange(shares);
            db.files.Remove(file);
            db.SaveChanges();

            try { ftpService.DeleteFile(file.path); } catch { }

            return Ok(new { success = true, message = "File deleted successfully" });
        }

        // Move file to a different folder (rename on FTP + update DB)
        [HttpPut]
       
        [Route("move")]
        public IHttpActionResult MoveFile(MoveFileDTO dto)
        {
            if (dto == null || dto.file_id == 0) return BadRequest("file_id required");

            var file = db.files.FirstOrDefault(x => x.file_id == dto.file_id);
            if (file == null) return NotFound();

            int? oldFolderId = file.folder_id;
            string fileName = file.name;
            string oldPath = file.path ?? "";
            string fileBaseName = System.IO.Path.GetFileName(oldPath);

            // Get destination folder info
            string newFolderPath = "";
            string destName = "root";
            string rootFolderNameForDesc = "root";

            if (dto.new_folder_id != null)
            {
                var targetFolder = db.folders.FirstOrDefault(x => x.folder_id == dto.new_folder_id);
                if (targetFolder == null) return BadRequest("Target folder not found");
                newFolderPath = targetFolder.path ?? "";
                destName = targetFolder.name;

                // Get root shared folder name for description
                int rootId = FindRootSharedFolder(dto.new_folder_id.Value);
                rootFolderNameForDesc = db.folders.Where(x => x.folder_id == rootId)
                    .Select(x => x.name).FirstOrDefault() ?? destName;
            }

            // Build new FTP path
            string newPath = string.IsNullOrEmpty(newFolderPath)
                ? fileBaseName
                : $"{newFolderPath}/{fileBaseName}";

            try
            {
                if (!string.IsNullOrEmpty(oldPath) && oldPath != newPath)
                    ftpService.Rename(oldPath, newPath);
            }
            catch { }

            file.folder_id = dto.new_folder_id;
            file.path = newPath;
            db.SaveChanges();

            // Notify OLD folder members
            if (oldFolderId != null)
            {
                string oldFolderName = db.folders
                    .Where(x => x.folder_id == oldFolderId)
                    .Select(x => x.name).FirstOrDefault() ?? "a folder";

                int oldNotifyId = FindRootSharedFolder(oldFolderId.Value);
                if (db.folder_shares.Any(x => x.folder_id == oldNotifyId))
                {
                    NotifyMembers(
                        sharedFolderId: oldNotifyId,
                        actorId: dto.user_id,
                        action: "file_move",
                        entityType: "file",
                        entityId: file.file_id,
                        description: $"moved file \"{fileName}\" into \"{destName}\" in \"{oldFolderName}\""
                    );
                    db.SaveChanges();
                }
            }

            // Notify NEW folder members (if different from old)
            if (dto.new_folder_id != null && dto.new_folder_id != oldFolderId)
            {
                int newNotifyId = FindRootSharedFolder(dto.new_folder_id.Value);
                if (db.folder_shares.Any(x => x.folder_id == newNotifyId))
                {
                    // Auto-share file with new folder members
                    var newMembers = db.folder_shares
                        .Where(x => x.folder_id == newNotifyId).ToList();
                    foreach (var m in newMembers)
                    {
                        bool exists = db.file_shares.Any(x =>
                            x.file_id == file.file_id && x.shared_to == m.shared_to);
                        if (!exists)
                            db.file_shares.Add(new file_shares
                            {
                                file_id = file.file_id,
                                shared_by = dto.user_id,
                                shared_to = m.shared_to,
                                can_view = m.can_view,
                                can_edit = m.can_edit
                            });
                    }

                    NotifyMembers(
                        sharedFolderId: newNotifyId,
                        actorId: dto.user_id,
                        action: "file_move",
                        entityType: "file",
                        entityId: file.file_id,
                        description: $"moved file \"{fileName}\" into \"{destName}\" in \"{rootFolderNameForDesc}\""
                    );
                    db.SaveChanges();
                }
            }

            return Ok(new { success = true, message = "File moved successfully" });
        }

        [HttpPost]
        [Route("moveFolder")]
        public IHttpActionResult MoveFolder(MoveFolderDTO dto)
        {
            if (dto == null || dto.folder_id == 0)
                return BadRequest("folder_id required");

            var folder = db.folders.FirstOrDefault(x => x.folder_id == dto.folder_id);
            if (folder == null) return NotFound();

            int? oldParentId = folder.parent_id;
            string folderName = folder.name;

            string oldPath = folder.path ?? "";
            string newParentPath = "";

            string destName = "root";

            // ─── Get destination folder ─────────────────────────────
            if (dto.new_parent_id != null)
            {
                if (dto.new_parent_id == dto.folder_id)
                    return BadRequest("Cannot move folder into itself");

                var target = db.folders.FirstOrDefault(x => x.folder_id == dto.new_parent_id);
                if (target == null) return BadRequest("Target folder not found");

                newParentPath = target.path ?? "";
                destName = target.name;

                // Prevent moving folder into its own child (important safety)
                if (IsChildFolder(dto.folder_id, dto.new_parent_id.Value))
                    return BadRequest("Cannot move folder into its subfolder");
            }

            // ─── Build new path ─────────────────────────────────────
            string newPath = string.IsNullOrEmpty(newParentPath)
                ? folderName
                : $"{newParentPath}/{folderName}";

            try
            {
                // rename/move folder in FTP
                if (!string.IsNullOrEmpty(oldPath) && oldPath != newPath)
                {
                    ftpService.Rename(oldPath, newPath);

                    // IMPORTANT: update all child paths recursively
                    UpdateChildFolderPaths(folder.folder_id, oldPath, newPath);
                }
            }
            catch
            {
                // log error if needed
            }

            // ─── Update DB ──────────────────────────────────────────
            folder.parent_id = dto.new_parent_id;
            folder.path = newPath;
            db.SaveChanges();

            // ─── NOTIFY OLD PARENT MEMBERS ──────────────────────────
            if (oldParentId != null)
            {
                int oldRoot = FindRootSharedFolder(oldParentId.Value);

                if (db.folder_shares.Any(x => x.folder_id == oldRoot))
                {
                    NotifyMembers(
                        sharedFolderId: oldRoot,
                        actorId: dto.user_id,
                        action: "folder_move",
                        entityType: "folder",
                        entityId: folder.folder_id,
                        description: $"moved folder \"{folderName}\""
                    );
                }
            }

            // ─── NOTIFY NEW PARENT MEMBERS ──────────────────────────
            if (dto.new_parent_id != null && dto.new_parent_id != oldParentId)
            {
                int newRoot = FindRootSharedFolder(dto.new_parent_id.Value);

                if (db.folder_shares.Any(x => x.folder_id == newRoot))
                {
                    NotifyMembers(
                        sharedFolderId: newRoot,
                        actorId: dto.user_id,
                        action: "folder_move",
                        entityType: "folder",
                        entityId: folder.folder_id,
                        description: $"moved folder \"{folderName}\" into \"{destName}\""
                    );
                }
            }

            db.SaveChanges();

            return Ok(new { success = true, message = "Folder moved successfully" });
        }
        private void UpdateChildFolderPaths(int folderId, string oldPath, string newPath)
        {
            var children = db.folders.Where(x => x.parent_id == folderId).ToList();

            foreach (var child in children)
            {
                if (!string.IsNullOrEmpty(child.path))
                {
                    child.path = child.path.Replace(oldPath, newPath);
                }

                UpdateChildFolderPaths(child.folder_id, oldPath, newPath);
            }

            db.SaveChanges();
        }
        private bool IsChildFolder(int folderId, int targetFolderId)
        {
            // Get all children of folderId recursively
            var children = db.folders.Where(f => f.parent_id == folderId).ToList();

            foreach (var child in children)
            {
                if (child.folder_id == targetFolderId)
                    return true;

                if (IsChildFolder(child.folder_id, targetFolderId))
                    return true;
            }

            return false;
        }


        // Copy file to a different folder on FTP and insert new DB record
        [HttpPost]
        [Route("copy")]
        public IHttpActionResult CopyFile(CopyFileDTO dto)
        {
            if (dto == null || dto.file_id == 0) return BadRequest("file_id required");

            var oldFile = db.files.FirstOrDefault(x => x.file_id == dto.file_id);
            if (oldFile == null) return NotFound();

            string extension = Path.GetExtension(oldFile.name);

            var newFile = new file
            {
                name = oldFile.name,
                type = oldFile.type,
                path = "",
                folder_id = dto.new_folder_id,
                uploader_id = dto.uploader_id,
                created_at = System.DateTime.Now,
                file_size = oldFile.file_size   // copy size too
            };
            db.files.Add(newFile);
            db.SaveChanges();

            string newStoredName = $"f_{newFile.file_id}{extension}";
            string newFolderPath = "";

            if (dto.new_folder_id != null)
            {
                var folder = db.folders.FirstOrDefault(x => x.folder_id == dto.new_folder_id);
                if (folder == null) return BadRequest("Folder not found");
                newFolderPath = folder.path ?? "";
            }

            string newPath = string.IsNullOrEmpty(newFolderPath)
                ? newStoredName
                : $"{newFolderPath}/{newStoredName}";

            try { ftpService.CopyFile(oldFile.path, newPath); } catch { }

            newFile.path = newPath;
            db.SaveChanges();

            return Ok(new { success = true, message = "File copied", new_file_id = newFile.file_id });
        }


        // FIX: GetStorageInfo — sums file_size column from DB
        // REQUIREMENT: Run this SQL once before deploying:
        //   ALTER TABLE files ADD file_size BIGINT NOT NULL DEFAULT 0;
        [HttpGet]
        [Route("storage/{user_id}")]
        public IHttpActionResult GetStorageInfo(int user_id)
        {
            var files = db.files.Where(x => x.uploader_id == user_id).ToList();

            long usedBytes = files
                .Sum(x => (x.file_size != null) ? (long)x.file_size : 0L);

            return Ok(new
            {
                success = true,
                used_bytes = usedBytes,
                total_bytes = 2147483648L,
                file_count = files.Count
            });
        }
        private int FindRootSharedFolder(int folderId)
        {
            int current = folderId;
            for (int i = 0; i < 15; i++)
            {
                if (db.folder_shares.Any(x => x.folder_id == current))
                    return current;
                var parent = db.folders.Where(x => x.folder_id == current)
                                       .Select(x => x.parent_id).FirstOrDefault();
                if (parent == null) break;
                current = parent.Value;
            }
            return folderId;
        }

        private void NotifyMembers(int sharedFolderId, int actorId,
            string action, string entityType, int entityId, string description)
        {
            var uids = db.folder_shares
                .Where(x => x.folder_id == sharedFolderId)
                .Select(x => x.shared_to).ToList();

            int? owner = db.folders.Where(x => x.folder_id == sharedFolderId)
                                   .Select(x => (int?)x.owner_id).FirstOrDefault();
            if (owner.HasValue && !uids.Contains(owner.Value))
                uids.Add(owner.Value);

            foreach (var uid in uids)
            {
                if (uid == actorId) continue;
                db.activities.Add(new activity
                {
                    user_id = uid,
                    actor_id = actorId,
                    action = action,
                    entity_type = entityType,
                    entity_id = entityId,
                    description = description,
                    created_at = System.DateTime.Now
                });
            }
        }

        [HttpDelete]
        [Route("leave/{file_id}")]
        public IHttpActionResult LeaveFile(int file_id, int user_id)
        {
            // 1. Remove share record
            var share = db.file_shares.FirstOrDefault(x =>
                x.file_id == file_id && x.shared_to == user_id);
            if (share != null)
            {
                db.file_shares.Remove(share);
            }

            // 2. Hide from this user's view
            bool alreadyHidden = db.user_hidden_items.Any(x =>
                x.user_id == user_id &&
                x.item_type == "file" &&
                x.item_id == file_id);

            if (!alreadyHidden)
            {
                db.user_hidden_items.Add(new user_hidden_items
                {
                    user_id = user_id,
                    item_type = "file",
                    item_id = file_id,
                    hidden_at = DateTime.Now
                });
            }

            db.SaveChanges();
            return Ok(new { success = true, message = "Removed from your view" });
        }
        [HttpGet]
        [Route("list-files")]
        public IHttpActionResult ListFiles()
        {
            var list = db.files.ToList();
            return Ok(new { success = true, files = list });
        }

    }

}