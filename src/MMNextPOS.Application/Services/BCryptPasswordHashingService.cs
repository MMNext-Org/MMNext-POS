using BCryptNet = BCrypt.Net.BCrypt;

namespace MMNextPOS.Application.Services
{
    public sealed class BCryptPasswordHashingService : IPasswordHashingService
    {
        public string HashPassword(string password)
            => BCryptNet.HashPassword(password, BCryptNet.GenerateSalt(12));

        public bool VerifyPassword(string password, string passwordHash)
            => BCryptNet.Verify(password, passwordHash);
    }
}
