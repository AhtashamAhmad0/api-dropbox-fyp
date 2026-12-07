using System;
using System.Linq;
using System.Net;
using System.Web.Http;
using ApiDropbox.Models.DTOs;

namespace ApiDropbox.Controllers.auth
{
    [RoutePrefix("api/auth")]
    public class AuthController : ApiController
    {
        DropboxDBEntities db = new DropboxDBEntities();

        // POST: api/auth/signup
        [HttpPost]
        [Route("signup")]
        public IHttpActionResult Signup(user user)
        {
            if (user == null ||
                string.IsNullOrEmpty(user.first_name) ||
                string.IsNullOrEmpty(user.last_name) ||
                string.IsNullOrEmpty(user.email) ||
                string.IsNullOrEmpty(user.password))
            {
                return BadRequest("All fields are required");
            }

            // Check if email already exists
            var existing = db.users.FirstOrDefault(x => x.email == user.email);
            if (existing != null)
            {
                return Content(HttpStatusCode.Conflict,
                    new { success = false, message = "Email already exists" });
            }

            // **Plain-text password for testing**
            // Remove this line if you want BCrypt hashing:
            // user.password = BCrypt.Net.BCrypt.HashPassword(user.password);

            // Optional fields
            // user.created_at = DateTime.Now;
            // user.is_active = true;

            db.users.Add(user);
            db.SaveChanges();

            return Ok(new { success = true, message = "Signup successful" });
        }

        // POST: api/auth/login
        [HttpPost]
        [Route("login")]
        public IHttpActionResult Login(LoginDTO dto)
        {
            if (dto == null ||
                string.IsNullOrEmpty(dto.email) ||
                string.IsNullOrEmpty(dto.password))
            {
                return BadRequest("Email and password required");
            }

            var user = db.users.FirstOrDefault(x => x.email == dto.email);

            if (user == null)
            {
                return Content(HttpStatusCode.Unauthorized,
                    new { success = false, message = "Invalid email or password" });
            }

            // **Plain-text comparison**
            if (dto.password != user.password)
            {
                return Content(HttpStatusCode.Unauthorized,
                    new { success = false, message = "Invalid email or password" });
            }

            return Ok(new
            {
                success = true,
                message = "Login successful",
                user_id = user.user_id,
                first_name = user.first_name,
                last_name = user.last_name,
                email = user.email
            });
        }
        // ✅ NEW: GET api/auth/find-by-email?email=john@example.com
        [HttpGet]
        [Route("find-by-email")]
        public IHttpActionResult FindByEmail(string email)
        {
            if (string.IsNullOrEmpty(email))
                return BadRequest("Email is required");

            var user = db.users.FirstOrDefault(x => x.email == email);

            if (user == null)
                return Content(HttpStatusCode.NotFound,
                    new { success = false, message = "User not found" });

            return Ok(new
            {
                success = true,
                user_id = user.user_id,
                name = user.first_name + " " + user.last_name
            });
        }
        [HttpGet]
        [Route("users")]
        public IHttpActionResult GetUsers()
        {
            var users = db.users
                .Where(x => x.is_active == true)
                .Select(x => new
                {
                    x.user_id,
                    x.first_name,
                    x.last_name,
                    x.email
                }).ToList();

            return Ok(new { success = true, users = users });
        }
        [HttpPut]
        [Route("change-password/{id}")]
        public IHttpActionResult ChangePassword(int id, ChangePasswordDTO dto)
        {
            var user = db.users.FirstOrDefault(x => x.user_id == id);

            if (user == null)
                return NotFound();

            if (user.password != dto.current_password)
                return Content(HttpStatusCode.BadRequest, new { success = false, message = "Current password incorrect" });

            user.password = dto.new_password;
            db.SaveChanges();

            return Ok(new { success = true, message = "Password updated" });
        }
        [HttpPost]
        [Route("feedback/create")]
        public IHttpActionResult CreateFeedback(FeedbackDTO dto)
        {
            if (dto == null || string.IsNullOrEmpty(dto.message))
                return BadRequest("Message required");

            var feedback = new feedback
            {
                user_id = dto.user_id,
                message = dto.message,
                created_at = DateTime.Now
            };

            db.feedbacks.Add(feedback);
            db.SaveChanges();

            return Ok(new { success = true, message = "Feedback submitted" });
        }
        [HttpPut]
        [Route("update/{id}")]
        public IHttpActionResult UpdateProfile(int id, UpdateProfileDTO dto)
        {
            try
            {
                var user = db.users.FirstOrDefault(x => x.user_id == id);
                if (user == null)
                    return Ok(new { success = false, message = "User not found" });

                user.first_name = dto.first_name.Trim();
                user.last_name = dto.last_name.Trim();

                db.SaveChanges();

                return Ok(new { success = true });
            }
            catch (Exception ex)
            {
                return InternalServerError(ex);
            }
        }
    }
}
