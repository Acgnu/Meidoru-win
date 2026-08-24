CREATE TABLE IF NOT EXISTS "app_secret_keys" (
  "secret_id" text(120) NOT NULL,
  "secret_key" TEXT(120) NOT NULL,
  "priv_domain" TEXT(30),
  "priv_sub_domain" TEXT(20),
  "platform" TEXT(20) NOT NULL,
  PRIMARY KEY ("secret_key")
);
CREATE TABLE IF NOT EXISTS "media_sync_config" (
  "id" INTEGER(11) NOT NULL ON CONFLICT IGNORE,
  "pc_path" TEXT(200) NOT NULL,
  "mobile_path" TEXT(200) NOT NULL,
  "enable" integer(1) NOT NULL DEFAULT 1,
  PRIMARY KEY ("id"),
  CONSTRAINT "uk_pc_path" UNIQUE ("pc_path" ASC) ON CONFLICT REPLACE,
  CONSTRAINT "uk_mobile_path" UNIQUE ("mobile_path" ASC) ON CONFLICT REPLACE
);
CREATE TABLE IF NOT EXISTS "contact" (
  "id" INTEGER(11) NOT NULL,
  "platform" TEXT(10) NOT NULL,
  "uid" text(20) NOT NULL,
  "name" TEXT(25) NOT NULL,
  "phone" TEXT(20),
  "avatar" blob,
  PRIMARY KEY ("id")
);