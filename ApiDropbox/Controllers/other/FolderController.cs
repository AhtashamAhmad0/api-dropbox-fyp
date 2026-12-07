using ApiDropbox.Models.DTOs;
using ApiDropbox.Service;
using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Web;
using System.Web.Http;

namespace ApiDropbox.Controllers.other
{
    [RoutePrefix("api/folder")]
    public class FolderController : ApiController
    {
        private DropboxDBEntities db = new DropboxDBEntities();
        private FtpService ftp = new FtpService();
        [HttpPost]
        [Route("upload")]
        // ── UPLOAD FOLDER ─────────────────────────────────────────────
        // POST api/folder/upload
        // Form fields: owner_id, folder_name, parent_id (optional)
        // Form files:  files[]  + relative_path_0, relative_path_1, …
        //
        // FIX: now creates real DB subfolder rows for every sub-directory
        //      found inside relative paths so the app shows the full tree.
        //      e.g. relative_path = "SubA/SubB/file.txt"
        //           → creates SubA inside root folder
        //           → creates SubB inside SubA
        //           → uploads file.txt into SubB
        
        public IHttpActionResult UploadFolder()
        {
            try
            {
                var request = HttpContext.Current.Request;

                string owner_id = request.Form["owner_id"];
                string parent_id = request.Form["parent_id"];
                string folder_name = request.Form["folder_name"];

                if (string.IsNullOrEmpty(owner_id) || string.IsNullOrEmpty(folder_name))
                    return BadRequest("owner_id and folder_name required");

                int ownerId = int.Parse(owner_id);
                int? parentId = string.IsNullOrEmpty(parent_id) || parent_id == "0"
                                 ? (int?)null
                                 : int.Parse(parent_id);

                // ── 1. Create the ROOT folder in DB ───────────────────
                folder rootFolder = new folder
                {
                    name = folder_name,
                    owner_id = ownerId,
                    parent_id = parentId,
                    created_date = DateTime.Now.Date,
                    created_time = DateTime.Now.TimeOfDay,
                    path = ""
                };
                db.folders.Add(rootFolder);
                db.SaveChanges();

                int rootFolderId = rootFolder.folder_id;

                string rootFtpPath = parentId != null
                    ? $"folder_{parentId}/folder_{rootFolderId}"
                    : $"folder_{rootFolderId}";

                ftp.EnsureDirectory(rootFtpPath);
                rootFolder.path = rootFtpPath;
                db.SaveChanges();

                // Auto-share root folder with parent members if nested
                if (parentId != null)
                    ShareWithParentMembers(rootFolderId, parentId.Value);

                // ── 2. Cache: "relative directory path" → folder DB row ──
                // Key   = relative dir path like "SubA/SubB"
                // Value = the folder DB object for that directory
                // This avoids creating duplicate DB rows for the same subdir.
                var dirCache = new Dictionary<string, folder>(
                    StringComparer.OrdinalIgnoreCase);

                string tempPath = HttpContext.Current.Server.MapPath("~/temp/");
                Directory.CreateDirectory(tempPath);

                // ── 3. Process each uploaded file ──────────────────────
                for (int i = 0; i < request.Files.Count; i++)
                {
                    var fileReq = request.Files[i];

                    string relativePath = request.Form[$"relative_path_{i}"];
                    if (string.IsNullOrEmpty(relativePath))
                    {
                        continue; // skip broken file path instead of flattening structure
                    }

                    // Normalise slashes
                    relativePath = relativePath.Replace("\\", "/").TrimStart('/');

                    // ── FIX: strip the root folder name from the relative path ──
                    // Frontend sends "semester 2/notes/file.txt"
                    // We strip "semester 2/" so it becomes "notes/file.txt"
                    // This prevents creating a duplicate root folder as a subfolder
                    var pathSegments = relativePath.Split('/');
                    if (pathSegments.Length > 1 &&
                        pathSegments[0].Equals(folder_name, StringComparison.OrdinalIgnoreCase))
                    {
                        relativePath = string.Join("/", pathSegments.Skip(1));
                    }
                    string fileName = Path.GetFileName(relativePath);

                    // Determine the sub-directory part
                    // e.g. "SubA/SubB/file.txt" → dirPart = "SubA/SubB"
                    string dirPart = relativePath.Contains("/")
                        ? relativePath.Substring(0, relativePath.LastIndexOf('/'))
                        : "";

                    // ── 3a. Resolve (or create) the target folder ──────
                    folder targetFolder = rootFolder;

                    if (!string.IsNullOrEmpty(dirPart))
                    {
                        targetFolder = EnsureSubfolderPath(
                            dirPart,
                            rootFolder,
                            rootFtpPath,
                            ownerId,
                            dirCache);
                    }

                    // ── 3b. Upload the file to FTP ─────────────────────
                    string ftpFilePath = $"{targetFolder.path}/{fileName}";
                    string localPath = Path.Combine(tempPath, Guid.NewGuid() + "_" + fileName);
                    fileReq.SaveAs(localPath);
                    // ✅ ADD THIS — read real size from saved temp file
                    long realSize = new FileInfo(localPath).Length;


                    file newFile = new file
                    {
                        name = fileName,
                        type = Path.GetExtension(fileName),
                        path = ftpFilePath,
                        uploader_id = ownerId,
                        folder_id = targetFolder.folder_id,
                        created_at = DateTime.Now,
                        file_size = realSize  // ✅ ADD THIS
                    };
                    db.files.Add(newFile);
                    db.SaveChanges();

                    ftp.UploadFile(localPath, ftpFilePath);
                    File.Delete(localPath);

                }

                return Ok(new { success = true, folder_id = rootFolderId });
            }
            catch (Exception ex)
            {
                return InternalServerError(ex);
            }
        }

        // ── HELPER: ensure every segment of "SubA/SubB/SubC" exists ──
        // Creates DB rows for any missing intermediate directories.
        // Returns the deepest folder (the one that should contain the file).
        private folder EnsureSubfolderPath(
            string dirPart,          // e.g. "SubA/SubB"
            folder rootFolder,       // the top-level uploaded folder
            string rootFtpPath,      // FTP path of the root folder
            int ownerId,
            Dictionary<string, folder> cache)
        {
            string[] segments = dirPart.Split('/');
            folder current = rootFolder;
            string builtKey = "";

            foreach (string seg in segments)
            {
                if (string.IsNullOrWhiteSpace(seg)) continue;

                builtKey = builtKey == "" ? seg : $"{builtKey}/{seg}";

                if (cache.ContainsKey(builtKey))
                {
                    current = cache[builtKey];
                    continue;
                }

                // Create the subfolder DB row
                folder sub = new folder
                {
                    name = seg,
                    owner_id = ownerId,
                    parent_id = current.folder_id,
                    created_date = DateTime.Now.Date,
                    created_time = DateTime.Now.TimeOfDay,
                    path = ""
                };
                db.folders.Add(sub);
                db.SaveChanges();

                // Build FTP path relative to root
                string subFtpPath = $"{current.path}/folder_{sub.folder_id}";
                ftp.EnsureDirectory(subFtpPath);
                sub.path = subFtpPath;
                db.SaveChanges();

                // Inherit sharing from parent folder
                ShareWithParentMembers(sub.folder_id, current.folder_id);

                cache[builtKey] = sub;
                current = sub;
            }

            return current;
        }

        // ── HELPER: auto-share subfolder with parent folder members ───
        private void ShareWithParentMembers(int subFolderId, int parentFolderId)
        {
            var parentMembers = db.folder_shares
                .Where(x => x.folder_id == parentFolderId)
                .ToList();

            foreach (var m in parentMembers)
            {
                bool exists = db.folder_shares.Any(x =>
                    x.folder_id == subFolderId && x.shared_to == m.shared_to);
                if (!exists)
                {
                    db.folder_shares.Add(new folder_shares
                    {
                        folder_id = subFolderId,
                        shared_to = m.shared_to,
                        shared_by = m.shared_by,
                        can_view = m.can_view,
                        can_edit = m.can_edit
                    });
                }
            }
            db.SaveChanges();
        }
        
        // 1. GET ALL FOLDERS (With Star Status for Refresh Fix)
        [HttpGet]
        [Route("list/{owner_id}")]
        public IHttpActionResult GetFolders(int owner_id)
        {
            try
            {
                var trashedFolderIds = db.trash_items
            .Where(t => t.item_type == "folder" && t.deleted_by == owner_id)
            .Select(t => t.original_id)
            .ToList();
                var foldersList = db.folders
                    .Where(x => x.owner_id == owner_id
                    && !trashedFolderIds.Contains(x.folder_id))
                    .ToList()
                    .Select(f => new {
                        f.folder_id,
                        f.name,
                        f.path,
                        f.parent_id,
                        f.created_date,
                        f.created_time,
                        // Check if this folder is starred by the user
                        is_starred = db.starred_folders.Any(s => s.folder_id == f.folder_id && s.user_id == owner_id)
                    })
                    .ToList();

                return Ok(new { success = true, folders = foldersList });
            }
            catch (Exception ex)
            {
                return InternalServerError(ex);
            }
        }

        // 2. CREATE FOLDER
        [HttpPost]
        [Route("create")]
        public IHttpActionResult CreateFolder(folder folder)
        {
            if (folder == null || string.IsNullOrEmpty(folder.name) || folder.owner_id == 0)
                return BadRequest("Missing required fields");

            try
            {
                folder.created_date = DateTime.Now.Date;
                folder.created_time = DateTime.Now.TimeOfDay;
                folder.path = "";

                db.folders.Add(folder);
                db.SaveChanges();

                int folderId = folder.folder_id;
                string ftpPath = folder.parent_id != null
                    ? $"folder_{folder.parent_id}/folder_{folderId}"
                    : $"folder_{folderId}";

                ftp.EnsureDirectory(ftpPath);

                folder.path = ftpPath;
                db.SaveChanges();
                //bool silent = Request.GetQueryNameValuePairs().Any(kv => kv.Key == "silent" && kv.Value == "true");
                //if(!silent && folder.parent_id != null)
                //{
                //    ShareWithParentMembers(folder.folder_id,folder.parent_id.Value)
                //}
                return Ok(new { success = true, folder_id = folderId, path = ftpPath });
            }
            catch (Exception ex)
            {
                return InternalServerError(ex);
            }
        }

        // 3. DELETE FOLDER (Recursive Delete: Stars -> Shares -> Files -> Folder)
        [HttpDelete]
        [Route("delete/{folder_id}")]
        public IHttpActionResult DeleteFolder(int folder_id,int user_id = 0)
        {
            var folder = db.folders.FirstOrDefault(x => x.folder_id == folder_id);
            //var file=db.files.Where(x=>x.folder_id==folder_id).Count();
            if (folder == null) return NotFound();
            
            string ftpPath = folder.path;

            // Notify BEFORE deleting so entity still exists
            int notifyId = FindRootSharedFolder(folder_id);
            if (db.folder_shares.Any(x => x.folder_id == notifyId))
            {
                string parentName = folder.parent_id != null
                    ? db.folders.Where(x => x.folder_id == folder.parent_id)
                          .Select(x => x.name).FirstOrDefault() ?? "a folder"
                    : "root";
                
                var filename = db.files.Where(x=>x.folder_id==folder_id).Count();
                var subfoders =db.folders.Where(x => x.parent_id == folder_id).Count();

                var subFolderIds = db.folders
    .Where(x => x.parent_id == folder_id)
    .Select(x => x.folder_id)
    .ToList();

                var fileinsubfolder = db.files
                    .Count(x => subFolderIds.Contains(x.file_id));




                NotifyMembers(
                    sharedFolderId: notifyId,

                    actorId: user_id != 0 ? user_id : folder.owner_id,
                    action: "folder_delete",
                    entityType: "folder",
                    entityId: folder_id,
                    description: $"deleted folder \"{folder.name}\" in \"{parentName}\" having \"{filename}\"" +
                    $"files and \"{subfoders}\" Subfolders and also Subfolder contain \"{fileinsubfolder}\" "
                );
                db.SaveChanges();
            }

            DeleteFolderRecursive(folder_id);
            try { ftp.DeleteDirectory(ftpPath); } catch { }
            return Ok(new { success = true, message = "Folder deleted" });
        }

        private void DeleteFolderRecursive(int folderId)
        {
            foreach (var sub in db.folders.Where(x => x.parent_id == folderId).ToList())
                DeleteFolderRecursive(sub.folder_id);

            var files = db.files.Where(x => x.folder_id == folderId).ToList();
            foreach (var f in files)
            {
                db.starred_files.RemoveRange(db.starred_files.Where(x => x.file_id == f.file_id).ToList());
                db.file_shares.RemoveRange(db.file_shares.Where(x => x.file_id == f.file_id).ToList());
                try { ftp.DeleteFile(f.path); } catch { }
            }
            db.files.RemoveRange(files);

            db.folder_shares.RemoveRange(db.folder_shares.Where(x => x.folder_id == folderId).ToList());
            db.starred_folders.RemoveRange(db.starred_folders.Where(x => x.folder_id == folderId).ToList());
            //db.activities.RemoveRange(db.activities.Where(x => x.entity_type == "folder" && x.entity_id == folderId).ToList());

            var folder = db.folders.FirstOrDefault(x => x.folder_id == folderId);
            if (folder != null) db.folders.Remove(folder);
            db.SaveChanges();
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
                    created_at = DateTime.Now
                });
            }
        }
        // ── DOWNLOAD FOLDER AS ZIP ────────────────────────────────────────
        [HttpGet]
        [Route("download/{folder_id}")]
        public HttpResponseMessage DownloadFolder(int folder_id)
        {
            var folder = db.folders.FirstOrDefault(x => x.folder_id == folder_id);
            if (folder == null)
                return Request.CreateResponse(HttpStatusCode.NotFound);

            string zipName = folder.name + ".zip";
            string baseTemp = System.Web.Hosting.HostingEnvironment.MapPath("~/temp/");
            Directory.CreateDirectory(baseTemp);

            string tempDir = Path.Combine(baseTemp, "folder_" + folder_id);
            string tempZip = Path.Combine(baseTemp, zipName);

            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            if (File.Exists(tempZip)) File.Delete(tempZip);

            Directory.CreateDirectory(tempDir);
            ftp.DownloadDirectory(folder.path, tempDir);
            ZipFile.CreateFromDirectory(tempDir, tempZip);
            Directory.Delete(tempDir, true);

            byte[] bytes = File.ReadAllBytes(tempZip);
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(bytes)
            };
            response.Content.Headers.ContentDisposition =
                new ContentDispositionHeaderValue("attachment") { FileName = zipName };
            response.Content.Headers.ContentType =
                new MediaTypeHeaderValue("application/zip");
            return response;
        }
        // 4. STAR / UNSTAR TOGGLE
        [HttpPost]
        [Route("star/toggle")]
        public IHttpActionResult ToggleStarFolder(starred_folders sf)
        {
            if (sf == null || sf.folder_id == 0 || sf.user_id == 0)
                return BadRequest("Invalid data");

            var existing = db.starred_folders.FirstOrDefault(x => x.folder_id == sf.folder_id && x.user_id == sf.user_id);

            if (existing != null)
            {
                // Already starred, so Unstar it
                db.starred_folders.Remove(existing);
                db.SaveChanges();
                return Ok(new { success = true, isStarred = false, message = "Unstarred" });
            }
            else
            {
                // Not starred, so Star it
                db.starred_folders.Add(sf);
                db.SaveChanges();
                return Ok(new { success = true, isStarred = true, message = "Starred" });
            }
        }
        [HttpGet]
        [Route("recent/{user_id}")]
        public IHttpActionResult RecentFolders(int user_id) 
        {
            var trashedFolderIds = db.trash_items
        .Where(t => t.item_type == "folder" && t.deleted_by == user_id)
        .Select(t => t.original_id)
        .ToList();
            var list = 
                db.folders.Where(x => x.owner_id == user_id
                                && !trashedFolderIds.Contains(x.folder_id))
                .OrderByDescending(x => x.folder_id).Take(20)
                .Select(x => new { x.folder_id, x.name, x.path, x.parent_id, x.owner_id })
                .ToList(); return Ok(new { success = true, folders = list }); 
        }
        // 5. RENAME FOLDERfolder/upload
        [HttpPut]
        [Route("rename")]
        public IHttpActionResult RenameFolder(RenameFolderDTO dto)
        {
            if (dto == null || dto.folder_id == 0 || string.IsNullOrEmpty(dto.new_name))
                return BadRequest("folder_id and new_name required");

            var folder = db.folders.FirstOrDefault(x => x.folder_id == dto.folder_id);
            if (folder == null) return NotFound();
            folder.name = dto.new_name;

            foreach (var uid in db.folder_shares.Where(x => x.folder_id == dto.folder_id).Select(x => x.shared_to).ToList())
            {
                if (uid == dto.user_id) continue;
                db.activities.Add(new activity
                {
                    user_id = uid,
                    actor_id = dto.user_id,
                    action = "folder_edit",
                    entity_type = "folder",
                    entity_id = dto.folder_id,
                    description = "renamed the folder",
                    created_at = DateTime.Now
                });
            }
            db.SaveChanges();
            return Ok(new { success = true, message = "Folder renamed" });
        }
        // ─── SUBFOLDERS ──────────────────────────────────────────
        [HttpGet]
        [Route("subfolders/{folder_id}")]
        public IHttpActionResult GetSubfolders(int folder_id)
        {
            var trashedFolderIds = db.trash_items
    .Where(t => t.item_type == "folder")
    .Select(t => t.original_id)
    .ToList();

            var list = db.folders.Where(x => x.parent_id == folder_id
             && !trashedFolderIds.Contains(x.folder_id))
                .Select(x => new { x.folder_id, x.name, x.path, x.parent_id, x.owner_id }).ToList();
            return Ok(new { success = true, folders = list });
        }


        [HttpPost]
        [Route("upload-batch")]
        public IHttpActionResult UploadBatch()
        {
            string tempPath = HttpContext.Current.Server.MapPath("~/temp/");
            Directory.CreateDirectory(tempPath);
            string localPath = null;
            try
            {
                var req = HttpContext.Current.Request;
                if (string.IsNullOrEmpty(req.Form["owner_id"]) || string.IsNullOrEmpty(req.Form["root_folder_id"]))
                    return BadRequest("owner_id and root_folder_id required");

                int ownerId = int.Parse(req.Form["owner_id"]);
                int rootFolderId = int.Parse(req.Form["root_folder_id"]);

                var rootFolder = db.folders.FirstOrDefault(x => x.folder_id == rootFolderId);
                if (rootFolder == null) return BadRequest("Root folder not found");
                if (req.Files.Count == 0) return BadRequest("No file received");

                var fileReq = req.Files[0];
                string relativePath = (req.Form["relative_path_0"] ?? "").Replace("\\", "/").Trim('/');
                relativePath = string.Join("/", relativePath.Split('/').Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => SanitizeFtpName(x)));
                if (string.IsNullOrEmpty(relativePath))
                    relativePath = Path.GetFileName(fileReq.FileName ?? "file");

                string originalName = Path.GetFileName(relativePath);
                if (string.IsNullOrEmpty(originalName)) return BadRequest("No filename");

                string safeName = SanitizeFtpName(originalName);

                string dirPart = "";
                if (relativePath.Contains("/"))
                    dirPart = relativePath.Substring(0, relativePath.LastIndexOf('/'));

                var targetFolder = string.IsNullOrEmpty(dirPart)
                    ? rootFolder
                    : EnsureSubfolderPath(dirPart, rootFolder, ownerId);

                localPath = Path.Combine(tempPath, Guid.NewGuid().ToString("N") + "_" + safeName);
                fileReq.SaveAs(localPath);
                long fileSize = new FileInfo(localPath).Length;

                string ftpPath = $"{targetFolder.path}/{safeName}";
                ftp.UploadFile(localPath, ftpPath);

                var newFile = new file
                {
                    name = originalName,
                    type = Path.GetExtension(originalName),
                    path = ftpPath,
                    uploader_id = ownerId,
                    folder_id = targetFolder.folder_id,
                    created_at = DateTime.Now,
                    file_size = fileSize
                };
                db.files.Add(newFile);
                db.SaveChanges();

                bool isFolderUpload = req.Form["is_folder_upload"] == "1";
                if (!isFolderUpload)
                {
                    NotifyFolderMembersOfUpload(rootFolderId, ownerId, newFile.file_id, originalName);
                }

                return Ok(new { success = true });
            }
            catch (Exception ex)
            {
                return Ok(new { error = ex.Message, stack = ex.StackTrace });
            }
            finally
            {
                if (localPath != null)
                    try { if (File.Exists(localPath)) File.Delete(localPath); } catch { }
            }
        }

        // ── HELPER: Notify all members of a shared folder about a file upload ──
        // Sends activity to every folder_shares member (and owner) except the uploader.
        // Called with the ROOT folder so subfolder uploads still reach all members.
        private void NotifyFolderMembersOfUpload(int folderId, int uploaderIdInt, int fileId, string originalName)
        {
            string folderName = db.folders
                .Where(x => x.folder_id == folderId)
                .Select(x => x.name)
                .FirstOrDefault() ?? "a folder";

            // Collect shared members
            var sharedMembers = db.folder_shares
                .Where(x => x.folder_id == folderId)
                .Select(x => new { x.shared_to, x.can_view, x.can_edit })
                .ToList();

            // Also include folder owner
            int? folderOwner = db.folders
                .Where(x => x.folder_id == folderId)
                .Select(x => (int?)x.owner_id)
                .FirstOrDefault();

            var notifyUserIds = sharedMembers.Select(x => x.shared_to).ToList();
            if (folderOwner.HasValue && !notifyUserIds.Contains(folderOwner.Value))
                notifyUserIds.Add(folderOwner.Value);

            foreach (var userId in notifyUserIds)
            {
                if (userId == uploaderIdInt) continue; // never notify yourself

                db.activities.Add(new activity
                {
                    user_id = userId,
                    actor_id = uploaderIdInt,
                    action = "file_upload",
                    entity_type = "file",
                    entity_id = fileId,
                    description = $"uploaded {originalName} in {folderName}",
                    created_at = DateTime.Now
                });

                // Auto-share the file with folder members so they can access it
                bool alreadyShared = db.file_shares.Any(x =>
                    x.file_id == fileId && x.shared_to == userId);

                if (!alreadyShared)
                {
                    var perm = sharedMembers.FirstOrDefault(x => x.shared_to == userId);
                    db.file_shares.Add(new file_shares
                    {
                        file_id = fileId,
                        shared_by = uploaderIdInt,
                        shared_to = userId,
                        can_view = perm != null ? perm.can_view : true,
                        can_edit = perm != null ? perm.can_edit : false
                    });
                }
            }
            db.SaveChanges();
        }

        // Removes special chars that break FTP paths
        private static string SanitizeFtpName(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            var bad = new[] { '(', ')', '[', ']', '{', '}', '\'', '"', '!', '@', '#', '$', '%', '^', '&', '*', '+', '=', '|', '<', '>', '?', ',' };
            foreach (char c in bad) name = name.Replace(c, '_');
            while (name.Contains("__")) name = name.Replace("__", "_");
            return name.Trim('_').Trim();
        }

        // Walks "SubA/SubB" — checks DB before creating to avoid duplicates.
        // NEW: When a subfolder is created inside a shared folder, sends a
        //      "folder_upload" notification with folder name + uploader name.
        private folder EnsureSubfolderPath(string dirPart, folder rootFolder, int ownerId)
        {
            folder current = rootFolder;

            // Get uploader's full name once for use in notifications
            string uploaderName = db.users
                .Where(u => u.user_id == ownerId)
                .Select(u => u.first_name + " " + u.last_name)
                .FirstOrDefault() ?? "Someone";
            int depth = 0; // Track depth — only notify at depth 0 (top-level folder)

            foreach (string seg in dirPart.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string t = seg.Trim();
                if (string.IsNullOrEmpty(t)) continue;

                var existing = db.folders.FirstOrDefault(x =>
                    x.parent_id == current.folder_id && x.owner_id == ownerId && x.name == t);

                if (existing != null) { current = existing; continue; }

                // Create new subfolder
                var sub = new folder
                {
                    name = t,
                    owner_id = ownerId,
                    parent_id = current.folder_id,
                    created_date = DateTime.Now.Date,
                    created_time = DateTime.Now.TimeOfDay,
                    path = ""
                };
                db.folders.Add(sub);
                db.SaveChanges();

                string subFtp = $"{current.path}/folder_{sub.folder_id}";
                ftp.EnsureDirectory(subFtp);
                sub.path = subFtp;
                db.SaveChanges();

                // Share new subfolder with parent folder members
                ShareWithParentMembers(sub.folder_id, current.folder_id);
                // Deeper subfolders are part of the same folder upload — skip them
                if (depth == 0)              // ── NEW: Notify parent folder members that a folder was uploaded ──
                {
                    string parentName = db.folders
                  .Where(x => x.folder_id == current.folder_id)
                  .Select(x => x.name).FirstOrDefault() ?? "a folder";
                    NotifyFolderCreatedInSharedFolder(
                    parentFolderId: current.folder_id,
                    newSubFolderId: sub.folder_id,
                    folderName: t,
                    uploaderId: ownerId,
                    uploaderName: uploaderName,
                    parentName: parentName);
                }
                current = sub;
                depth++;
            }
            return current;
        }

        // ── NEW HELPER: Notify shared folder members when a new subfolder is created ──
        // Sends notification with the subfolder name and the uploader's full name.
        private void NotifyFolderCreatedInSharedFolder(
            int parentFolderId, int newSubFolderId,
            string folderName, int uploaderId, string uploaderName, string parentName = "")
        {
            // Get shared members of the parent folder
            var sharedMembers = db.folder_shares
                .Where(x => x.folder_id == parentFolderId)
                .Select(x => x.shared_to)
                .ToList();

            int? parentOwner = db.folders
                .Where(x => x.folder_id == parentFolderId)
                .Select(x => (int?)x.owner_id)
                .FirstOrDefault();

            if (parentOwner.HasValue && !sharedMembers.Contains(parentOwner.Value))
                sharedMembers.Add(parentOwner.Value);

            if (string.IsNullOrEmpty(parentName))
                parentName = db.folders.Where(x => x.folder_id == parentFolderId)
                    .Select(x => x.name).FirstOrDefault() ?? "a folder";


            foreach (var userId in sharedMembers)
            {
                if (userId == uploaderId) continue; // skip self

                // "folder_upload" action — shown in activity_screen with folder icon
                db.activities.Add(new activity
                {
                    user_id = userId,
                    actor_id = uploaderId,
                    action = "folder_upload",
                    entity_type = "folder",
                    entity_id = newSubFolderId,
                    // Description includes both folder name and uploader name
                    description = $" uploaded folder \"{folderName}\" in \"{parentName}\"",
                    created_at = DateTime.Now
                });
            }
            db.SaveChanges();
        }
        [HttpGet]
        [Route("chkfileinsubfolder")]
        public IHttpActionResult CountCheck(int folder_id)
        {
            
            var fileinsubfolder = db.files.Where(x => x.folder_id == folder_id).Select(x => new
            {
                folder_id = x.folder.folder_id
            }).Count();

            return Ok(new { success = true, users = fileinsubfolder});

        }

        [HttpDelete]
[Route("leave/{folder_id}")]
public IHttpActionResult LeaveFolder(int folder_id, int user_id)
{
    // 1. Remove share record
    var shareRecord = db.folder_shares.FirstOrDefault(x =>
        x.folder_id == folder_id && x.shared_to == user_id);
    if (shareRecord != null)
    {
        db.folder_shares.Remove(shareRecord);
    }

    // 2. Hide from this user's view
    bool alreadyHidden = db.user_hidden_items.Any(x =>
        x.user_id == user_id &&
        x.item_type == "folder" &&
        x.item_id == folder_id);

    if (!alreadyHidden)
    {
        db.user_hidden_items.Add(new user_hidden_items
        {
            user_id   = user_id,
            item_type = "folder",
            item_id   = folder_id,
            hidden_at = DateTime.Now
        });
    }

    db.SaveChanges();
    return Ok(new { success = true, message = "Removed from your view" });
}
    }
}