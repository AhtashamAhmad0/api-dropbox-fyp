using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Web.Http;
using ApiDropbox.Models.DTOs;

namespace ApiDropbox.Controllers.other
{
    [RoutePrefix("api/share")]

    public class ShareController : ApiController
    {
        DropboxDBEntities db = new DropboxDBEntities();
        // POST api/share/share-user
        [HttpPost]
        [Route("share-user")]
        public IHttpActionResult ShareFile(file_shares share)
        {
            var exists = db.file_shares
                .FirstOrDefault(x => x.file_id == share.file_id && x.shared_to == share.shared_to);

            if (exists != null)
                return Content(System.Net.HttpStatusCode.Conflict,
                    new { success = false, message = "File already shared with this user" });

            db.file_shares.Add(share);
            db.SaveChanges();
            // ✅ ADD THIS — log activity so recipient sees notification
            var activity = new activity
            {
                user_id = share.shared_to,           // recipient sees it
                actor_id = share.shared_by,           // sender
                action = "file_share",
                entity_type = "file",
                entity_id = share.file_id,
                permission = share.can_edit == true ? "edit" : "view",
                created_at = DateTime.Now
            };

            db.activities.Add(activity);
            db.SaveChanges();

            return Ok(new { success = true, message = "File shared successfully" });
        }

        // GET api/share/shared-with-me/{user_id}
        [HttpGet]
        [Route("shared-with-me/{user_id}")]
        public IHttpActionResult SharedWithMe(int user_id)
        {
            var list = db.file_shares
                .Where(x => x.shared_to == user_id)
                .Select(x => new
                {
                    x.file.file_id,
                    x.file.name,
                    x.file.path,
                    x.can_view,
                    x.can_edit,
                    x.shared_by,
                    shared_by_name = db.users
                .Where(u => u.user_id == x.shared_by)
                .Select(u => u.first_name + " " + u.last_name)
                .FirstOrDefault()
                }).ToList();

            return Ok(new { success = true, files = list });
        }


        [HttpPut]
        [Route("file-access")]
        public IHttpActionResult UpdateFileAccess(UpdateFileAccessDTO dto)
        {
            if (dto == null || dto.file_id == 0 || dto.shared_to == 0 || string.IsNullOrEmpty(dto.access))
                return BadRequest("Missing fields");

            var share = db.file_shares.FirstOrDefault(x =>
                x.file_id == dto.file_id && x.shared_to == dto.shared_to);

            if (share == null)
                return NotFound();

            share.can_view = true;
            share.can_edit = dto.access == "edit";

            db.SaveChanges();

            return Ok(new { success = true, message = "File access updated successfully" });
        }
        [HttpDelete]
        [Route("remove-file-access/{file_id}/{shared_to}")]
        public IHttpActionResult RemoveFileAccess(int file_id, int shared_to)
        {
            var share = db.file_shares.FirstOrDefault(x =>
                x.file_id == file_id && x.shared_to == shared_to);

            if (share == null)
                return NotFound();

            db.file_shares.Remove(share);
            db.SaveChanges();

            return Ok(new { success = true, message = "File access removed successfully" });
        }

    }
}

