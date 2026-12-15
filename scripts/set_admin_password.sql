-- Set admin password to: Admin@123
-- BCrypt hash generated with work factor 12
UPDATE Core.users
SET spassword_hash = '$2a$12$LQv3c1yqBo9SkvXS7Qj.ke4RDUFJyf5VKYJ1RNjBGgGOjR4FqGKGy',
    spassword_salt = 'bcrypt_embedded',
    dtupdated_at = GETDATE()
WHERE susername = 'admin';

-- Verify the update
SELECT uid, susername, sfull_name, spassword_hash, spassword_salt 
FROM Core.users 
WHERE susername = 'admin';
