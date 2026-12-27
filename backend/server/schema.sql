CREATE DATABASE IF NOT EXISTS desknotes
  CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;

USE desknotes;

CREATE TABLE IF NOT EXISTS users (
  id BIGINT NOT NULL AUTO_INCREMENT,
  username VARCHAR(64) NOT NULL,
  password_hash VARCHAR(255) NOT NULL,
  role VARCHAR(16) NOT NULL DEFAULT 'user',
  is_active BOOLEAN NOT NULL DEFAULT TRUE,
  public_signup BOOLEAN NOT NULL DEFAULT FALSE,
  created_at DATETIME(6) NOT NULL,
  last_login_at DATETIME(6) NULL,
  PRIMARY KEY (id),
  UNIQUE KEY uq_users_username (username),
  KEY ix_users_public_signup (public_signup)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS auth_tokens (
  id BIGINT NOT NULL AUTO_INCREMENT,
  user_id BIGINT NOT NULL,
  token_hash CHAR(64) NOT NULL,
  created_at DATETIME(6) NOT NULL,
  expires_at DATETIME(6) NOT NULL,
  PRIMARY KEY (id),
  UNIQUE KEY uq_auth_tokens_hash (token_hash),
  KEY ix_auth_tokens_user (user_id),
  CONSTRAINT fk_auth_tokens_user FOREIGN KEY (user_id) REFERENCES users(id) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS notes (
  id BIGINT NOT NULL AUTO_INCREMENT,
  user_id BIGINT NOT NULL,
  note_id VARCHAR(64) NOT NULL,
  title VARCHAR(512) NOT NULL DEFAULT '',
  source VARCHAR(128) NOT NULL DEFAULT 'DeskNotes',
  category VARCHAR(64) NOT NULL DEFAULT '待分类',
  category_locked BOOLEAN NOT NULL DEFAULT FALSE,
  source_hash VARCHAR(64) NOT NULL DEFAULT '',
  text LONGTEXT NOT NULL,
  rtf LONGTEXT NOT NULL,
  x INT NOT NULL DEFAULT 0,
  y INT NOT NULL DEFAULT 0,
  width INT NOT NULL DEFAULT 340,
  height INT NOT NULL DEFAULT 280,
  color VARCHAR(32) NOT NULL DEFAULT 'Yellow',
  font_size FLOAT NOT NULL DEFAULT 11,
  created_utc DATETIME(6) NOT NULL,
  modified_utc DATETIME(6) NOT NULL,
  deleted BOOLEAN NOT NULL DEFAULT FALSE,
  updated_at DATETIME(6) NOT NULL,
  PRIMARY KEY (id),
  UNIQUE KEY uq_notes_user_note (user_id, note_id),
  KEY ix_notes_user_modified (user_id, modified_utc),
  KEY ix_notes_user_updated (user_id, updated_at),
  CONSTRAINT fk_notes_user FOREIGN KEY (user_id) REFERENCES users(id) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS update_devices (
 user_id BIGINT NOT NULL,device_id VARCHAR(64) NOT NULL,device_name VARCHAR(128) NOT NULL DEFAULT '',
 installed_version VARCHAR(32) NOT NULL DEFAULT '',seen_push_id VARCHAR(36) NOT NULL DEFAULT '',
 last_seen_at DATETIME(6) NOT NULL,PRIMARY KEY(user_id,device_id),KEY ix_update_devices_last_seen_at(last_seen_at),
 CONSTRAINT fk_update_devices_user FOREIGN KEY(user_id) REFERENCES users(id) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
CREATE TABLE IF NOT EXISTS release_push (
 id INT NOT NULL,push_id VARCHAR(36) NOT NULL DEFAULT '',pushed_version VARCHAR(32) NOT NULL DEFAULT '',
 release_sha256 VARCHAR(64) NOT NULL DEFAULT '',pushed_at DATETIME(6) NULL,PRIMARY KEY(id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS signup_control (
 id INT NOT NULL,window_start DATETIME(6) NOT NULL,attempts INT NOT NULL DEFAULT 0,PRIMARY KEY(id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
CREATE TABLE IF NOT EXISTS signup_rate (
 source_key VARCHAR(64) NOT NULL,window_start DATETIME(6) NOT NULL,attempts INT NOT NULL DEFAULT 0,
 last_seen_at DATETIME(6) NOT NULL,PRIMARY KEY(source_key),KEY ix_signup_rate_last_seen_at(last_seen_at)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
