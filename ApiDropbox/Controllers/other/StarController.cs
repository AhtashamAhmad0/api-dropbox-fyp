using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Web.Http;

namespace ApiDropbox.Controllers.other
{
    [RoutePrefix("api/star")]
    public class StarController : ApiController
    {
        DropboxDBEntities db = new DropboxDBEntities();
        [HttpPost]
        [Route("file")]
        public IHttpActionResult StarFile(starred_files model)
        {
            var exists = db.starred_files
                .FirstOrDefault(x => x.user_id == model.user_id && x.file_id == model.file_id);

            if (exists != null)
                return Content(System.Net.HttpStatusCode.Conflict,
                    new { success = false, message = "File already starred" });

            db.starred_files.Add(model);
            db.SaveChanges();

            return Ok(new { success = true, message = "File starred" });
        }

        // DELETE api/star/file
        [HttpDelete]
        [Route("file")]
        public IHttpActionResult UnstarFile(starred_files model)
        {
            var star = db.starred_files
                .FirstOrDefault(x => x.user_id == model.user_id && x.file_id == model.file_id);

            if (star == null)
                return NotFound();

            db.starred_files.Remove(star);
            db.SaveChanges();

            return Ok(new { success = true, message = "File unstarred" });
        }

        // GET api/star/files/{user_id}
        [HttpGet]
        [Route("files/{user_id}")]
        public IHttpActionResult GetStarredFiles(int user_id)
        {
            var list = db.starred_files
                .Where(x => x.user_id == user_id)
                .Select(x => new
                {
                    x.file_id,
                    x.file.name,
                    x.file.path
                }).ToList();

            return Ok(new { success = true, files = list });
        }
        // GET api/star/files-all/{user_id} - NEW ENDPOINT
        [HttpGet]
        [Route("files-all/{user_id}")]
        public IHttpActionResult GetAllStarredFiles(int user_id)
        {
            try
            {
                // Get ALL starred files for user (root files + folder files)
                var starredFiles = db.starred_files
                    .Where(x => x.user_id == user_id)
                    .Select(x => new
                    {
                        file_id = x.file_id,
                        name = x.file.name,
                        path = x.file.path,
                        folder_id = x.file.folder_id,  // Include folder info
                        created_at = x.file.created_at,
                        size = x.file.file_size
                    })
                    .ToList();

                return Ok(new
                {
                    success = true,
                    files = starredFiles
                });
            }
            catch (Exception ex)
            {
                return InternalServerError(ex);
            }
        }

    }
}
