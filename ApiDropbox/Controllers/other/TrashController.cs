// ============================================================
// TrashController.cs
// Handles soft-delete (move to trash), restore, permanent delete
//
// Required DB table (run this SQL once):
//
//   CREATE TABLE trash_items (
//     trash_id      INT IDENTITY(1,1) PRIMARY KEY,
//     item_type     NVARCHAR(10) NOT NULL,   -- 'file' | 'folder'
//     original_id   INT NOT NULL,
//     name          NVARCHAR(255) NOT NULL,
//     deleted_by    INT NOT NULL,
//     deleted_at    DATETIME NOT NULL DEFAULT GETDATE()
//   );
//
// Add to DropboxDBEntities (EF model):
//   public DbSet<trash_item> trash_items { get; set; }
//
// Add model class:
//   public class trash_item {
//     public int trash_id { get; set; }
//     public string item_type { get; set; }
//     public int original_id { get; set; }
//     public string name { get; set; }
//     public int deleted_by { get; set; }
//     public DateTime deleted_at { get; set; }
//   }
// ============================================================

using ApiDropbox.Service;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Web.Http;
using ApiDropbox.Models.DTOs;

namespace ApiDropbox.Controllers.other
{
    [RoutePrefix("api/trash")]
    public class TrashController : ApiController
    {
        private readonly DropboxDBEntities db = new DropboxDBEntities();
        private readonly FtpService ftp = new FtpService();

        // ── 1. GET TRASH LIST ─────────────────────────────────────────
        // GET api/trash/list/{user_id}
        [HttpGet]
        [Route("list/{user_id}")]
        public IHttpActionResult GetTrash(int user_id)
        {
            var items = db.trash_items
                .Where(x => x.deleted_by == user_id)
                .OrderByDescending(x => x.deleted_at)
                .Select(x => new
                {
                    x.trash_id,
                    x.item_type,
                    x.original_id,
                    x.name,
                    x.deleted_at,
                    deleted_by_name = db.users
                        .Where(u => u.user_id == x.deleted_by)
                        .Select(u => u.first_name + " " + u.last_name)
                        .FirstOrDefault()
                })
                .ToList();

            return Ok(new { success = true, items });
        }
        // ── 2. MOVE TO TRASH (soft delete) ────────────────────────────
        // POST api/trash/move-to-trash
        // Body: { item_type, original_id, name, user_id }
        [HttpPost]
        [Route("move-to-trash")]
        public IHttpActionResult MoveToTrash(MoveToTrashDTO dto)
        {
            if (dto == null || dto.original_id == 0 || string.IsNullOrEmpty(dto.item_type))
                return BadRequest("item_type, original_id, and user_id required");

            try
            {
                // Prevent duplicate trash entries for the same item
                bool alreadyTrashed = db.trash_items.Any(x =>
                    x.item_type == dto.item_type && x.original_id == dto.original_id);
                if (alreadyTrashed)
                    return Ok(new { success = true, message = "Already in trash" });

                db.trash_items.Add(new trash_items
                {
                    item_type = dto.item_type,
                    original_id = dto.original_id,
                    name = dto.name,
                    deleted_by = dto.user_id,
                    deleted_at = DateTime.Now
                });
                db.SaveChanges();

                return Ok(new { success = true, message = "Moved to trash" });
            }
            catch (Exception ex)
            {
                return InternalServerError(ex);
            }
        }
        // ── 3. RESTORE FROM TRASH ─────────────────────────────────────
        // POST api/trash/restore
        // Body: { trash_id, item_type, original_id, user_id }
        [HttpPost]
        [Route("restore")]
        public IHttpActionResult RestoreFromTrash(RestoreTrashDTO dto)
        {
            if (dto == null || dto.trash_id == 0)
                return BadRequest("trash_id required");

            try
            {
                var trashEntry = db.trash_items.FirstOrDefault(x => x.trash_id == dto.trash_id);
                if (trashEntry == null)
                    return NotFound();

                // Simply remove the trash record — the original file/folder
                // still exists in its own table (soft delete never removed it)
                db.trash_items.Remove(trashEntry);
                db.SaveChanges();

                return Ok(new { success = true, message = "Item restored" });
            }
            catch (Exception ex)
            {
                return InternalServerError(ex);
            }
        }
        // ── 4. PERMANENT DELETE ───────────────────────────────────────
        // DELETE api/trash/delete-permanent/{trash_id}
        //        ?item_type=file|folder&original_id=N&user_id=N
        [HttpDelete]
        [Route("delete-permanent/{trash_id}")]
        public IHttpActionResult PermanentDelete(
            int trash_id,
            string item_type,
            int original_id,
            int user_id)
        {
            try
            {
                // Remove trash entry
                var trashEntry = db.trash_items.FirstOrDefault(x => x.trash_id == trash_id);
                if (trashEntry != null)
                {
                    db.trash_items.Remove(trashEntry);
                    db.SaveChanges();
                }

                // Now hard-delete the actual item
                if (item_type == "folder")
                {
                    DeleteFolderRecursive(original_id);
                }
                else
                {
                    var file = db.files.FirstOrDefault(x => x.file_id == original_id);
                    if (file != null)
                    {
                        db.starred_files.RemoveRange(
                            db.starred_files.Where(x => x.file_id == original_id).ToList());
                        db.file_shares.RemoveRange(
                            db.file_shares.Where(x => x.file_id == original_id).ToList());
                        string filePath = file.path;
                        db.files.Remove(file);
                        db.SaveChanges();
                        try { ftp.DeleteFile(filePath); } catch { }
                    }
                }

                return Ok(new { success = true, message = "Permanently deleted" });
            }
            catch (Exception ex)
            {
                return InternalServerError(ex);
            }
        }
        // ── 5. EMPTY TRASH ────────────────────────────────────────────
        // DELETE api/trash/empty/{user_id}
        [HttpDelete]
        [Route("empty/{user_id}")]
        public IHttpActionResult EmptyTrash(int user_id)
        {
            try
            {
                var items = db.trash_items.Where(x => x.deleted_by == user_id).ToList();

                foreach (var item in items)
                {
                    if (item.item_type == "folder")
                    {
                        DeleteFolderRecursive(item.original_id);
                    }
                    else
                    {
                        var file = db.files.FirstOrDefault(x => x.file_id == item.original_id);
                        if (file != null)
                        {
                            db.starred_files.RemoveRange(
                                db.starred_files.Where(x => x.file_id == item.original_id).ToList());
                            db.file_shares.RemoveRange(
                                db.file_shares.Where(x => x.file_id == item.original_id).ToList());
                            string filePath = file.path;
                            db.files.Remove(file);
                            db.SaveChanges();
                            try { ftp.DeleteFile(filePath); } catch { }
                        }
                    }
                }

                db.trash_items.RemoveRange(items);
                db.SaveChanges();

                return Ok(new { success = true, message = "Trash emptied" });
            }
            catch (Exception ex)
            {
                return InternalServerError(ex);
            }
        }
        // ── Private: recursive folder hard delete ─────────────────────
        private void DeleteFolderRecursive(int folderId)
        {
            foreach (var sub in db.folders.Where(x => x.parent_id == folderId).ToList())
                DeleteFolderRecursive(sub.folder_id);

            var files = db.files.Where(x => x.folder_id == folderId).ToList();
            foreach (var f in files)
            {
                db.starred_files.RemoveRange(
                    db.starred_files.Where(x => x.file_id == f.file_id).ToList());
                db.file_shares.RemoveRange(
                    db.file_shares.Where(x => x.file_id == f.file_id).ToList());
                try { ftp.DeleteFile(f.path); } catch { }
            }
            db.files.RemoveRange(files);

            db.folder_shares.RemoveRange(
                db.folder_shares.Where(x => x.folder_id == folderId).ToList());
            db.starred_folders.RemoveRange(
                db.starred_folders.Where(x => x.folder_id == folderId).ToList());

            var folder = db.folders.FirstOrDefault(x => x.folder_id == folderId);
            if (folder != null)
            {
                try { ftp.DeleteDirectory(folder.path); } catch { }
                db.folders.Remove(folder);
            }
            db.SaveChanges();
        }
        // ── 6. BULK RESTORE ──────────────────────────────────────────
        [HttpPost]
        [Route("bulk-restore")]
        public IHttpActionResult BulkRestore(List<RestoreTrashDTO> dtos)
        {
            if (dtos == null || !dtos.Any()) return BadRequest("No items provided");
            try
            {
                var ids = dtos.Select(d => d.trash_id).ToList();
                var items = db.trash_items.Where(x => ids.Contains(x.trash_id)).ToList();
                db.trash_items.RemoveRange(items);
                db.SaveChanges();
                return Ok(new { success = true, message = $"{items.Count} items restored" });
            }
            catch (Exception ex) { return InternalServerError(ex); }
        }

        // ── 7. BULK DELETE ───────────────────────────────────────────
        [HttpPost]
        [Route("bulk-delete-permanent")]
        public IHttpActionResult BulkDelete(List<RestoreTrashDTO> dtos)
        {
            if (dtos == null || !dtos.Any()) return BadRequest("No items provided");
            try
            {
                foreach (var item in dtos)
                {
                    // Re-using your existing logic for each item
                    PermanentDelete(item.trash_id, item.item_type, item.original_id, item.user_id);
                }
                return Ok(new { success = true, message = "Bulk deletion complete" });
            }
            catch (Exception ex) { return InternalServerError(ex); }    
        }
    }


}
