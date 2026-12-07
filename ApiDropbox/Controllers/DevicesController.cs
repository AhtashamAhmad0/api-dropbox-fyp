using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Http;
using ApiDropbox.Models; // Ensure your EF models are here

namespace ApiDropbox.Controllers
{
    [RoutePrefix("api/devices")]
    public class DevicesController : ApiController
    {
        DropboxDBEntities db = new DropboxDBEntities();

        // GET api/devices/{userId}
        [HttpGet]
        [Route("{userId}")]
        public IHttpActionResult GetDevices(int userId)
        {
            var devices = db.UserDevices
                .Where(x => x.UserId == userId && x.IsActive == true)
                .OrderByDescending(x => x.LastActive)
                .Select(x => new
                {
                    x.Id,
                    x.DeviceName,
                    x.DeviceType,
                    x.IPAddress,
                    x.LastActive,
                    x.IsActive
                }).ToList();

            return Ok(new { success = true, devices = devices });
        }

        // DELETE api/devices/remove/{id}
        [HttpDelete]
        [Route("remove/{id}")]
        public IHttpActionResult RemoveDevice(int id)
        {
            var device = db.UserDevices.Find(id);
            if (device == null) return NotFound();

            // Soft delete by setting IsActive to false
            device.IsActive = false;
            db.SaveChanges();

            return Ok(new { success = true, message = "Device disconnected" });
        }
        // POST api/devices/register
        [HttpPost]
        [Route("register")]
        public IHttpActionResult RegisterDevice([FromBody] UserDevice device)
        {
            // Check if THIS user already has a session on THIS browser
            var existingSession = db.UserDevices.FirstOrDefault(x =>
                x.UserId == device.UserId &&
                x.UserAgent == device.UserAgent &&
                x.IsActive == true);

            if (existingSession != null)
            {
                // Just update the time
                existingSession.LastActive = DateTime.Now;
            }
            else
            {
                // New browser/device
                device.LastActive = DateTime.Now;
                device.IsActive = true;
                db.UserDevices.Add(device);
            }

            db.SaveChanges();
            return Ok(new { success = true, message = "Device registered" });
        }
    }
}