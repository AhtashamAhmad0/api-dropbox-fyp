using ApiDropbox.Models.DTOs;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Web.Http;

namespace ApiDropbox.Controllers.other
{
    [RoutePrefix("api/share-folder")]
    public class ShareFolderController : ApiController
    {
        DropboxDBEntities db = new DropboxDBEntities();        // POST api/share/folder
        [HttpPost]
        [Route("folder")]

        public IHttpActionResult ShareFolder(folder_shares share)
        {
            var exists = db.folder_shares
                .FirstOrDefault(x => x.folder_id == share.folder_id && x.shared_to == share.shared_to);

            if (exists != null)
                return Content(System.Net.HttpStatusCode.Conflict,
                    new { success = false, message = "Folder already shared with this user" });

            db.folder_shares.Add(share);
            db.SaveChanges();
            // ── Log activity so recipient sees it in Team Activity tab ──
            try
            {
                var activity = new activity
                {
                    user_id = share.shared_to,          // who receives the notification
                    actor_id = share.shared_by,          // who did the sharing
                    action = "folder_share",
                    entity_type = "folder",
                    entity_id = share.folder_id,    
                    description = share.can_edit == true
                                    ? "shared a folder with you (Can Edit)"
                                    : "shared a folder with you (Can View)",
                    permission = share.can_edit == true ? "edit" : "view",
                    created_at = DateTime.Now
                };
                db.activities.Add(activity);
                db.SaveChanges();
            }
            catch { /* activity logging must never break the share itself */ }
            return Ok(new { success = true, message = "Folder shared successfully" });
        }

        // GET api/share/folders-with-me/{user_id}
        [HttpGet]
        [Route("folders-with-me/{user_id}")]
        public IHttpActionResult FoldersWithMe(int user_id)
        {
            var list = db.folder_shares
                .Where(x => x.shared_to == user_id)
                .Select(x => new
                {
                    x.folder.folder_id,
                    x.folder.name,
                    x.folder.path,
                    x.can_view,
                    x.can_edit,
                    x.shared_by
                }).ToList();

            return Ok(new { success = true, folders = list });
        }
        [HttpGet]
        [Route("shared-with/{user_id}")]
        public IHttpActionResult GetFoldersSharedWithUser(int user_id)
        {
            var folders = db.folder_shares
                .Where(x => x.shared_to == user_id)
                .OrderByDescending(x => x.shared_at)
                .Select(x => new
                {
                    folder_id = x.folder.folder_id,

                    name = x.folder.name,
                    path = x.folder.path,
                    owner_id = x.folder.owner_id,
                    parent_id = x.folder.parent_id,
                    created_at = x.shared_at,   // use shared_at as the "when shared" date
                    can_view = x.can_view,
                    can_edit = x.can_edit,
                    shared_by = x.shared_by
                })
                .ToList();

            return Ok(new { success = true, folders = folders });
        }
        [HttpPut]
        [Route("folder-access")]
        public IHttpActionResult UpdateFolderAccess(UpdateFolderAccessDTO dto)
        {
            if (dto == null || dto.folder_id == 0 || dto.shared_to == 0 || string.IsNullOrEmpty(dto.access))
                return BadRequest("Missing fields");

            var share = db.folder_shares.FirstOrDefault(x =>
                x.folder_id == dto.folder_id && x.shared_to == dto.shared_to);

            if (share == null)
                return NotFound();

            share.can_view = true;
            share.can_edit = dto.access == "edit";

            db.SaveChanges();

            return Ok(new { success = true, message = "Folder access updated successfully" });
        }
        [HttpDelete]
        [Route("remove-folder-access/{folder_id}/{shared_to}")]
        public IHttpActionResult RemoveFolderAccess(int folder_id, int shared_to)
        {
            var share = db.folder_shares.FirstOrDefault(x =>
                x.folder_id == folder_id && x.shared_to == shared_to);

            if (share == null)
                return NotFound();

            db.folder_shares.Remove(share);
            db.SaveChanges();

            return Ok(new { success = true, message = "Folder access removed successfully" });
        }
        // GET api/share-folder/members/{folder_id}
        // ── GetFolderMembers ──────────────────────────────────────────
        // GET api/share-folder/members/{folder_id}
        //
        // Returns the folder OWNER plus all shared-to users.
        // Flutter circles show EVERYONE with access, no duplicates.
        //
        // Response shape per member:
        //   user_id, first_name, last_name, email, role
        //   role = "Owner" | "Can edit" | "Can view"
        [HttpGet]
        [Route("members/{folder_id}")]
        public IHttpActionResult GetFolderMembers(int folder_id)
        {
            var members = new List<object>();

            // 1. Get owner info via explicit lookup (no lazy loading)
            var folderInfo = db.folders
                .Where(x => x.folder_id == folder_id)
                .Select(x => new { x.owner_id })
                .FirstOrDefault();

            if (folderInfo != null)
            {
                var owner = db.users.FirstOrDefault(u => u.user_id == folderInfo.owner_id);
                if (owner != null)
                {
                    members.Add(new
                    {
                        user_id = owner.user_id,
                        first_name = owner.first_name,
                        last_name = owner.last_name,
                        email = owner.email,
                        role = "Owner",
                        can_view = true,
                        can_edit = true
                    });
                }
            }

            // 2. Add shared-to users – load to memory first, then join users
            var sharedRows = db.folder_shares
                .Where(x => x.folder_id == folder_id)
                .Select(x => new { x.shared_to, x.can_view, x.can_edit })
                .ToList();

            foreach (var s in sharedRows)
            {
                // Skip if this person is already the owner
                if (folderInfo != null && s.shared_to == folderInfo.owner_id) continue;

                var usr = db.users.FirstOrDefault(u => u.user_id == s.shared_to);
                if (usr == null) continue;

                members.Add(new
                {
                    user_id = usr.user_id,
                    first_name = usr.first_name,
                    last_name = usr.last_name,
                    email = usr.email,
                    role = s.can_edit ? "Can edit" : "Can view",
                    can_view = s.can_view,
                    can_edit = s.can_edit
                });
            }

            return Ok(new { success = true, members });
        }

    }
}
