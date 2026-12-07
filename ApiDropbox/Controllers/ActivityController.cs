// ActivityController.cs — COMPLETE FIXED VERSION
// ═══════════════════════════════════════════════════════════════
// GET api/activity/notifications/{user_id}
//
// Returns all activity rows for the user where actor != user.
// Now returns a 'description' field that is the FULL human-readable
// sentence so Flutter just shows it directly — no building needed.
//
// Description format examples:
//  file_share    → "Zainab Ali shared a file with edit access"
//  folder_share  → "Fatima Ali shared folder "Photos" with view access"
//  file_upload   → "Usman Khan uploaded "report.pdf" in "Work""
//  folder_upload → "Ali Khan uploaded folder "Docs" in "Work""
//  file_rename   → "Ali Saeed renamed file "old.pdf" to "new.pdf" in "Work""
//  file_delete   → "Fatima Ali deleted file "report.pdf" in "Work""
//  file_move     → "Sahil Ali moved file "report.pdf" into "Archive" in "Work""
//  folder_create → "Ali Khan created folder "Reports" in "Work""
//  folder_rename → "Ahmed Khan renamed folder "Old" to "New" in "Work""
//  folder_delete → "Ali Saeed deleted folder "Reports" in "Work""
//  folder_move   → "Sahil Ali moved folder "Reports" into "Archive" in "Work""
//  access_remove → "Ahmed Khan removed you from "Work""
//  access_change → "Ahmed Khan changed your access from view to edit in "Work""
// ═══════════════════════════════════════════════════════════════

using ApiDropbox.Models;
using System.Linq;
using System.Web.Http;

namespace ApiDropbox.Controllers
{
    [RoutePrefix("api/activity")]
    public class ActivityController : ApiController
    {
        DropboxDBEntities db = new DropboxDBEntities();

        // Notifications tab: file_share actions only
        //[HttpGet]
        //[Route("notifications/{user_id}")]
        //public IHttpActionResult GetNotifications(int user_id)
        //{
        //    var list = db.activities
        //        .Where(x => x.user_id == user_id && x.action == "file_share")
        //        .OrderByDescending(x => x.created_at)
        //        .Select(x => new
        //        {
        //            x.action,
        //            x.entity_type,
        //            x.entity_id,
        //            x.permission,
        //            x.created_at,
        //            entity_name = db.files
        //                .Where(f => f.file_id == x.entity_id)
        //                .Select(f => f.name)
        //                .FirstOrDefault(),
        //            actor = db.users
        //                .Where(u => u.user_id == x.actor_id)
        //                .Select(u => u.first_name)
        //                .FirstOrDefault()
        //        }).ToList();

        //    return Ok(new { success = true, data = list });
        //}

        // Team tab: folder_share / folder_edit actions
        //[HttpGet]
        //[Route("team/{user_id}")]
        //public IHttpActionResult GetTeamActivity(int user_id)
        //{
        //    var list = db.activities
        //        .Where(x => x.user_id == user_id && (x.action == "folder_share" || x.action == "folder_edit"))
        //        .OrderByDescending(x => x.created_at)
        //        .Select(x => new
        //        {
        //            x.action,
        //            x.entity_type,
        //            x.entity_id,
        //            x.permission,
        //            x.description,
        //            x.created_at,
        //            entity_name = db.folders
        //                .Where(f => f.folder_id == x.entity_id)
        //                .Select(f => f.name)
        //                .FirstOrDefault(),
        //            actor = db.users
        //                .Where(u => u.user_id == x.actor_id)
        //                .Select(u => u.first_name)
        //                .FirstOrDefault()
        //        }).ToList();

        //    return Ok(new { success = true, data = list });
        //}

        //[HttpGet]
        //[Route("notifications/{user_id}")]
        //public IHttpActionResult GetNotifications(int user_id)
        //{
        //    var list = db.activities
        //        .Where(x => x.user_id == user_id && x.actor_id != user_id)
        //        .OrderByDescending(x => x.created_at)
        //        .Select(x => new
        //        {
        //            x.action,
        //            x.entity_type,
        //            x.entity_id,
        //            x.permission,
        //            x.description,
        //            x.created_at,
        //            entity_name = x.entity_type == "file"
        //                ? db.files.Where(f => f.file_id == x.entity_id).Select(f => f.name).FirstOrDefault()
        //                : db.folders.Where(f => f.folder_id == x.entity_id).Select(f => f.name).FirstOrDefault(),
        //            actor = db.users
        //                .Where(u => u.user_id == x.actor_id)
        //                .Select(u => u.first_name + " " + u.last_name)
        //                .FirstOrDefault()
        //        }).ToList();

        //    return Ok(new { success = true, data = list });
        //}
        [HttpGet]
        [Route("notifications/{user_id}")]
        public IHttpActionResult GetNotifications(int user_id)
        {
            var list = db.activities
                .Where(x => x.user_id == user_id && x.actor_id != user_id)
                .OrderByDescending(x => x.created_at)
                .ToList() // bring to memory so we can do string work
                .Select(x =>
                {
                    // Actor full name
                    string actorName = db.users
                        .Where(u => u.user_id == x.actor_id)
                        .Select(u => u.first_name + " " + u.last_name)
                        .FirstOrDefault() ?? "Someone";

                    // Entity name (file or folder)
                    string entityName = x.entity_type == "file"
                        ? db.files.Where(f => f.file_id == x.entity_id)
                              .Select(f => f.name).FirstOrDefault() ?? ""
                        : db.folders.Where(f => f.folder_id == x.entity_id)
                              .Select(f => f.name).FirstOrDefault() ?? "";

                    // Build the full human-readable description
                    // If backend already stored a rich description, use it directly.
                    // Otherwise build from action + permission.
                    string fullDescription = BuildDescription(
                        action: x.action,
                        actorName: actorName,
                        entityName: entityName,
                        entityType: x.entity_type,
                        permission: x.permission,
                        stored: x.description   // from DB (may already be rich)
                    );

                    return new
                    {
                        x.action,
                        x.entity_type,
                        x.entity_id,
                        x.permission,
                        entity_name = entityName,
                        actor = actorName,
                        description = fullDescription,   // ← full sentence
                        x.created_at
                    };
                })
                .ToList();

            return Ok(new { success = true, data = list });
        }

        // ── Builds the human-readable notification sentence ───────
        private string BuildDescription(string action, string actorName,
            string entityName, string entityType, string permission, string stored)
        {
            // If backend already stored a rich description (from FolderController fixes),
            // prefix it with the actor name.
            // e.g. stored = "renamed file \"old.pdf\" to \"new.pdf\" in \"Work\""
            // → "Ali Saeed renamed file "old.pdf" to "new.pdf" in "Work""
            if (!string.IsNullOrWhiteSpace(stored) &&
                !stored.StartsWith("shared") &&
                !stored.StartsWith("updated") &&
                !stored.StartsWith("upload a") &&
                !stored.StartsWith("deleted a") &&
                !stored.StartsWith("renamed the"))
            {
                // Stored description is already rich — just prefix actor
                return $"{actorName} {stored}";
            }

            // Fall back to building from action type
            string perm = permission == "edit" ? "with edit access" : "with view access";

            switch (action)
            {
                case "file_share":
                    return $"{actorName} shared a file \"{entityName}\" {perm}";

                case "folder_share":
                    return $"{actorName} shared folder \"{entityName}\" {perm}";

                case "file_upload":
                    // stored = "uploaded "filename" in "foldername""
                    return !string.IsNullOrWhiteSpace(stored)
                        ? $"{actorName} {stored}"
                        : $"{actorName} uploaded \"{entityName}\"";

                case "folder_upload":
                    return !string.IsNullOrWhiteSpace(stored)
                        ? $"{actorName} {stored}"
                        : $"{actorName} uploaded folder \"{entityName}\"";

                case "file_rename":
                    return !string.IsNullOrWhiteSpace(stored)
                        ? $"{actorName} {stored}"
                        : $"{actorName} renamed file \"{entityName}\"";

                case "file_delete":
                    return !string.IsNullOrWhiteSpace(stored)
                        ? $"{actorName} {stored}"
                        : $"{actorName} deleted file \"{entityName}\"";

                case "file_move":
                    return !string.IsNullOrWhiteSpace(stored)
                        ? $"{actorName} {stored}"
                        : $"{actorName} moved file \"{entityName}\"";

                case "folder_create":
                    return !string.IsNullOrWhiteSpace(stored)
                        ? $"{actorName} {stored}"
                        : $"{actorName} created folder \"{entityName}\"";

                case "folder_rename":
                    return !string.IsNullOrWhiteSpace(stored)
                        ? $"{actorName} {stored}"
                        : $"{actorName} renamed folder \"{entityName}\"";

                case "folder_delete":
                    return !string.IsNullOrWhiteSpace(stored)
                        ? $"{actorName} {stored}"
                        : $"{actorName} deleted folder \"{entityName}\"";

                case "folder_move":
                    return !string.IsNullOrWhiteSpace(stored)
                        ? $"{actorName} {stored}"
                        : $"{actorName} moved folder \"{entityName}\"";

                case "folder_edit":
                    // Legacy action — kept for backward compat
                    return !string.IsNullOrWhiteSpace(stored)
                        ? $"{actorName} {stored}"
                        : $"{actorName} edited \"{entityName}\"";

                case "access_remove":
                    // stored = "removed you from "foldername""
                    return !string.IsNullOrWhiteSpace(stored)
                        ? $"{actorName} {stored}"
                        : $"{actorName} removed you from \"{entityName}\"";

                case "access_change":
                    // stored = "changed your access from view to edit in "foldername""
                    return !string.IsNullOrWhiteSpace(stored)
                        ? $"{actorName} {stored}"
                        : $"{actorName} changed your access in \"{entityName}\"";

                default:
                    return !string.IsNullOrWhiteSpace(stored)
                        ? $"{actorName} {stored}"
                        : $"{actorName} updated \"{entityName}\"";
            }
        }

    }
}