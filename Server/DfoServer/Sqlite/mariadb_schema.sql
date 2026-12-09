-- Auto-generated MariaDB 10.11+ InnoDB schema for DNF 95 (SaveVersion = 225)
-- Generated from SQLite baseline (292 tables, 68 indexes, 39 triggers)
SET NAMES utf8mb4 COLLATE utf8mb4_bin;
SET FOREIGN_KEY_CHECKS = 0;

CREATE TABLE IF NOT EXISTS `schema_meta` (
  `id` TINYINT NOT NULL PRIMARY KEY,
  `save_version` INT NOT NULL,
  `baseline_id` VARCHAR(64) NOT NULL,
  `updated_at` BIGINT NOT NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `item_making_skill_info` (
  `charac_no` BIGINT PRIMARY KEY,
  `account` VARCHAR(160) NOT NULL,
  `weapon` BIGINT NOT NULL DEFAULT 0 CHECK(weapon BETWEEN 0 AND 1000),
  `cloth` BIGINT NOT NULL DEFAULT 0 CHECK(cloth BETWEEN 0 AND 1000),
  `leather` BIGINT NOT NULL DEFAULT 0 CHECK(leather BETWEEN 0 AND 1000),
  `light_armor` BIGINT NOT NULL DEFAULT 0 CHECK(light_armor BETWEEN 0 AND 1000),
  `heavy_armor` BIGINT NOT NULL DEFAULT 0 CHECK(heavy_armor BETWEEN 0 AND 1000),
  `plate` BIGINT NOT NULL DEFAULT 0 CHECK(plate BETWEEN 0 AND 1000),
  `amulet` BIGINT NOT NULL DEFAULT 0 CHECK(amulet BETWEEN 0 AND 1000),
  `wrist` BIGINT NOT NULL DEFAULT 0 CHECK(wrist BETWEEN 0 AND 1000),
  `ring` BIGINT NOT NULL DEFAULT 0 CHECK(ring BETWEEN 0 AND 1000),
  `support` BIGINT NOT NULL DEFAULT 0 CHECK(support BETWEEN 0 AND 1000),
  `magic_stone` BIGINT NOT NULL DEFAULT 0 CHECK(magic_stone BETWEEN 0 AND 1000),
  FOREIGN KEY (`charac_no`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_permanent_stats` (
  `character_id` BIGINT PRIMARY KEY,
  `account` VARCHAR(160) NOT NULL,
  `max_hp` BIGINT NOT NULL CHECK(max_hp BETWEEN 0 AND 4294967295),
  `max_mp` BIGINT NOT NULL CHECK(max_mp BETWEEN 0 AND 4294967295),
  `strength` BIGINT NOT NULL CHECK(strength BETWEEN 0 AND 32767),
  `vitality` BIGINT NOT NULL CHECK(vitality BETWEEN 0 AND 32767),
  `intelligence` BIGINT NOT NULL CHECK(intelligence BETWEEN 0 AND 32767),
  `spirit` BIGINT NOT NULL CHECK(spirit BETWEEN 0 AND 32767),
  `move_speed` BIGINT NOT NULL CHECK(move_speed BETWEEN 0 AND 4294967295),
  `all_element_resistance` BIGINT NOT NULL CHECK(all_element_resistance BETWEEN 0 AND 32767),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_assault_daily` (
  `character_id` BIGINT PRIMARY KEY,
  `account` VARCHAR(160) NOT NULL,
  `day` BIGINT NOT NULL,
  `clear_count` BIGINT NOT NULL CHECK(clear_count BETWEEN 0 AND 255),
  `hidden_count` BIGINT NOT NULL CHECK(hidden_count BETWEEN 0 AND 255),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_consumable_states` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `kind` BIGINT NOT NULL CHECK(kind IN(0,1)),
  `item_id` BIGINT NOT NULL CHECK(item_id>0),
  `until_ms` BIGINT NOT NULL CHECK(until_ms>0),
  `maintenance` BIGINT NOT NULL CHECK(maintenance BETWEEN 0 AND 15 AND (kind=0 OR maintenance<=7)),
  `cool_group` BIGINT NOT NULL,
  PRIMARY KEY (`character_id`, `kind`, `item_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_crack_daily` (
  `character_id` BIGINT PRIMARY KEY,
  `account` VARCHAR(160) NOT NULL,
  `day` BIGINT NOT NULL,
  `clear_count` BIGINT NOT NULL CHECK(clear_count BETWEEN 0 AND 1000000),
  `daily_reward` BIGINT NOT NULL CHECK(daily_reward IN (0,1)),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_growup_change` (
  `character_id` BIGINT PRIMARY KEY,
  `account` VARCHAR(160) NOT NULL,
  `change_count` BIGINT NOT NULL CHECK(change_count BETWEEN 1 AND 127),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_exp_bonus` (
  `character_id` BIGINT PRIMARY KEY,
  `account` VARCHAR(160) NOT NULL,
  `until_unix` BIGINT NOT NULL CHECK(until_unix>=0),
  `permille` BIGINT NOT NULL CHECK(permille BETWEEN 0 AND 10000),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_expert_job` (
  `character_id` BIGINT PRIMARY KEY,
  `account` VARCHAR(160) NOT NULL,
  `job_type` BIGINT NOT NULL CHECK(job_type BETWEEN 1 AND 4),
  `expertness` BIGINT NOT NULL DEFAULT 0 CHECK(expertness>=0),
  `learned_recipes` LONGTEXT NOT NULL DEFAULT '[]' CHECK(json_valid(learned_recipes) AND LOWER(JSON_TYPE(learned_recipes))='array' AND JSON_LENGTH(learned_recipes)<=255),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_expert_meta` (
  `character_id` BIGINT PRIMARY KEY,
  `account` VARCHAR(160) NOT NULL,
  `giveup_state` BIGINT NOT NULL DEFAULT 0 CHECK(giveup_state BETWEEN 0 AND 3),
  `machine_grade` BIGINT NOT NULL DEFAULT 1 CHECK(machine_grade BETWEEN 0 AND 11),
  `machine_endurance` BIGINT NOT NULL DEFAULT 300 CHECK(machine_endurance>=0),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_teleport_cooldowns` (
  `character_id` BIGINT PRIMARY KEY,
  `account` VARCHAR(160) NOT NULL,
  `potion_until` BIGINT NOT NULL CHECK(potion_until>=0),
  `aura_until` BIGINT NOT NULL CHECK(aura_until>=0),
  `upgrade_aura_until` BIGINT NOT NULL DEFAULT 0 CHECK(upgrade_aura_until>=0),
  `party_aura_until` BIGINT NOT NULL DEFAULT 0 CHECK(party_aura_until>=0),
  `privilege_until` BIGINT NOT NULL DEFAULT 0 CHECK(privilege_until>=0),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `cube_premium` (
  `charac_no` BIGINT PRIMARY KEY,
  `selected` BIGINT NOT NULL CHECK(selected IN (0,1)),
  `cube_type` BIGINT NOT NULL CHECK(cube_type BETWEEN -1 AND 5),
  FOREIGN KEY (`charac_no`) REFERENCES `characters` (`id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_adventures` (
  `account` VARCHAR(160) PRIMARY KEY,
  `revision` BIGINT NOT NULL CHECK(revision>=0),
  `name` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(name)>0),
  `created_date` BIGINT NOT NULL CHECK(created_date BETWEEN 19000101 AND 99991231),
  `level` BIGINT NOT NULL CHECK(level BETWEEN 1 AND 255),
  `experience` BIGINT NOT NULL CHECK(experience>=0),
  `remainder` LONGTEXT NOT NULL,
  `capsule_experience` BIGINT NOT NULL CHECK(capsule_experience>=0),
  `brave_experience` BIGINT NOT NULL CHECK(brave_experience>=0),
  `points` LONGBLOB NOT NULL CHECK(OCTET_LENGTH(points)=20),
  `month` BIGINT NOT NULL CHECK(month BETWEEN 190001 AND 999912),
  `name_initialized` BIGINT NOT NULL DEFAULT 1 CHECK(name_initialized IN (0,1)),
  `capsule_week` BIGINT NOT NULL DEFAULT 0 CHECK(capsule_week>=0),
  `login_streak_days` BIGINT NOT NULL DEFAULT 0 CHECK(login_streak_days>=0),
  `last_login_day` BIGINT NOT NULL DEFAULT 0 CHECK(last_login_day>=0),
  `opening_experience` LONGTEXT NOT NULL DEFAULT '0' CHECK(1=1),
  `excluded_experience` LONGTEXT NOT NULL DEFAULT '0' CHECK(1=1),
  `legacy_capsule_reserve` BIGINT NOT NULL DEFAULT 0 CHECK(1=1 AND legacy_capsule_reserve>=0),
  FOREIGN KEY (`account`) REFERENCES `accounts` (`account_id`),
  KEY `__fk_ref_0` (`account`),
  `__ci_account_adventure_name_0` VARCHAR(160) COLLATE utf8mb4_unicode_ci GENERATED ALWAYS AS (`name`) VIRTUAL,
  KEY `account_adventure_name` (`__ci_account_adventure_name_0`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_tutorial_state` (
  `character_id` BIGINT PRIMARY KEY,
  `account` VARCHAR(160) NOT NULL,
  `dungeon_id` BIGINT NOT NULL CHECK(dungeon_id>0),
  `completed` BIGINT NOT NULL CHECK(completed IN(0,1)),
  `reward_received` BIGINT NOT NULL CHECK(reward_received IN(0,1)),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`),
  KEY `__fk_ref_0` (`character_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_tutorial_receipts` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `event_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(event_id)=32),
  `kind` LONGTEXT NOT NULL CHECK(kind IN('death','settlement','reward','skip','clear')),
  `instance_id` LONGTEXT NOT NULL CHECK(CHAR_LENGTH(instance_id)=32),
  `task_attempt` BIGINT NOT NULL CHECK(task_attempt>=0),
  `epoch` BIGINT NOT NULL CHECK(epoch>=0),
  `map_id` BIGINT NOT NULL CHECK(map_id>=0),
  `subject` BIGINT NOT NULL CHECK(subject>=0),
  `experience` BIGINT NOT NULL CHECK(experience BETWEEN 0 AND 4294967295),
  `before_revision` BIGINT NOT NULL CHECK(before_revision>=0),
  `revision` BIGINT NOT NULL CHECK(revision=before_revision+1),
  `plan_snapshot` LONGTEXT NOT NULL CHECK(CHAR_LENGTH(plan_snapshot)>0),
  PRIMARY KEY (`character_id`, `event_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`),
  FOREIGN KEY (`character_id`) REFERENCES `character_tutorial_state` (`character_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `schema_metadata` (
  `key` VARCHAR(160) NOT NULL PRIMARY KEY,
  `value` LONGTEXT NOT NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_dungeon_state` (
  `character_id` BIGINT NOT NULL PRIMARY KEY,
  `account` VARCHAR(160) NOT NULL,
  `next_object_key` BIGINT NOT NULL CHECK(next_object_key BETWEEN 1 AND 65536),
  `last_attempt` BIGINT NOT NULL CHECK(last_attempt>=0),
  `capsule_experience` BIGINT NOT NULL CHECK(capsule_experience BETWEEN 0 AND 4294967295),
  `proficiency_level` BIGINT NOT NULL CHECK(proficiency_level BETWEEN 0 AND 4294967295),
  `proficiency_experience` BIGINT NOT NULL CHECK(proficiency_experience>=0),
  `recommended_dungeon_clears` BIGINT NOT NULL DEFAULT 0 CHECK(recommended_dungeon_clears BETWEEN 0 AND 65535),
  `practice_day` BIGINT NOT NULL DEFAULT 0 CHECK(practice_day BETWEEN 0 AND 3652058),
  `practice_used` BIGINT NOT NULL DEFAULT 0 CHECK(practice_used BETWEEN 0 AND 3 AND (practice_day>0 OR practice_used=0)),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `accounts` (
  `account_id` VARCHAR(160) PRIMARY KEY,
  `salt` LONGBLOB NOT NULL,
  `password_hash` LONGBLOB NOT NULL,
  `iterations` BIGINT NOT NULL,
  `disabled` BIGINT NOT NULL DEFAULT 0,
  `revision` BIGINT NOT NULL DEFAULT 1,
  KEY `__fk_ref_0` (`account_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `characters` (
  `id` BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY,
  `account` VARCHAR(160) NOT NULL,
  `slot` BIGINT NOT NULL CHECK(slot BETWEEN 0 AND 61),
  `name` VARCHAR(160) NOT NULL COLLATE utf8mb4_unicode_ci UNIQUE,
  `revision` BIGINT NOT NULL DEFAULT 0,
  `town` BIGINT NOT NULL,
  `area` BIGINT NOT NULL,
  `x` BIGINT NOT NULL,
  `y` BIGINT NOT NULL,
  `direction` BIGINT NOT NULL,
  `return_town` BIGINT,
  `return_area` BIGINT,
  `return_x` BIGINT,
  `return_y` BIGINT,
  `return_direction` BIGINT,
  `job` BIGINT NOT NULL DEFAULT 0 CHECK(job BETWEEN 0 AND 15),
  `grow_type` BIGINT NOT NULL DEFAULT 0 CHECK(grow_type BETWEEN 0 AND 127),
  `level` BIGINT NOT NULL DEFAULT 1 CHECK(level BETWEEN 1 AND 95),
  `accepted_story_level` BIGINT NOT NULL DEFAULT 0 CHECK(accepted_story_level BETWEEN 0 AND 95),
  `gold` BIGINT NOT NULL DEFAULT 0 CHECK(gold BETWEEN 0 AND 4294967295),
  `experience` BIGINT NOT NULL DEFAULT 0 CHECK(experience BETWEEN 0 AND 9223372036854775807),
  `inventory_expansion` BIGINT NOT NULL DEFAULT 0 CHECK(inventory_expansion IN (0,8,16,24)),
  `revive_coins` BIGINT NOT NULL DEFAULT 0 CHECK(revive_coins BETWEEN 0 AND 2147483647),
  `win_points` BIGINT NOT NULL DEFAULT 0 CHECK(win_points BETWEEN 0 AND 2147483647),
  `gold_carry_limit` BIGINT NOT NULL DEFAULT 0 CHECK(gold_carry_limit BETWEEN 0 AND 2147483647),
  `auction_gold_limit` BIGINT NOT NULL DEFAULT 400000000 CHECK(auction_gold_limit BETWEEN 0 AND 2147483647),
  `cargo_capacity` BIGINT NOT NULL DEFAULT 8 CHECK(cargo_capacity BETWEEN 8 AND 264),
  `quest_cycle_day` BIGINT NOT NULL DEFAULT 0 CHECK(quest_cycle_day=0 OR quest_cycle_day BETWEEN 19000101 AND 99991231),
  `equipment_slot_flags` BIGINT NOT NULL DEFAULT 0 CHECK(equipment_slot_flags BETWEEN 0 AND 255),
  `emotion` BIGINT NOT NULL DEFAULT 0 CHECK(emotion BETWEEN 0 AND 32767),
  `blacklist_count` BIGINT NOT NULL DEFAULT 0 CHECK(1=1 AND blacklist_count BETWEEN 0 AND 2147483647),
  `avatar_expansion` BIGINT NOT NULL DEFAULT 105 CHECK(avatar_expansion BETWEEN 0 AND 315 AND avatar_expansion%7=0),
  `devil_usage` LONGTEXT NOT NULL DEFAULT '[]' CHECK(json_valid(devil_usage) AND LOWER(JSON_TYPE(devil_usage))='array'),
  `daily_booster_usage` LONGTEXT NOT NULL DEFAULT '[]' CHECK(json_valid(daily_booster_usage) AND LOWER(JSON_TYPE(daily_booster_usage))='array'),
  `weapon_skin_state` LONGTEXT NOT NULL DEFAULT '{"Owned":[],"Selected":0}' CHECK(json_valid(weapon_skin_state) AND LOWER(JSON_TYPE(weapon_skin_state))='object'),
  `stamina_until` BIGINT NOT NULL DEFAULT 0 CHECK(stamina_until>=0),
  `avatar_preset_state` LONGTEXT NOT NULL DEFAULT '{"Capacity":1,"Presets":[]}' CHECK(json_valid(avatar_preset_state) AND LOWER(JSON_TYPE(avatar_preset_state))='object'),
  `clone_title_item_id` BIGINT NOT NULL DEFAULT 0 CHECK(1=1 AND clone_title_item_id BETWEEN 0 AND 4294967295),
  `selected_skill_tree` BIGINT NOT NULL DEFAULT -1 CHECK(1=1 AND selected_skill_tree BETWEEN -1 AND 1),
  `npc_favor` LONGTEXT NOT NULL DEFAULT '[]' CHECK(json_valid(npc_favor) AND LOWER(JSON_TYPE(npc_favor))='array'),
  `knight_shield_deck` LONGTEXT NOT NULL DEFAULT '[0,0,0,0,0]' CHECK(json_valid(knight_shield_deck) AND LOWER(JSON_TYPE(knight_shield_deck))='array' AND JSON_LENGTH(knight_shield_deck)=5),
  `inventory_items_revision` BIGINT NOT NULL DEFAULT 0 CHECK(inventory_items_revision>=0),
  UNIQUE (`account`, `slot`),
  KEY `__fk_ref_0` (`id`),
  KEY `__fk_ref_1` (`id`, `account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_completed_quests` (
  `character_id` BIGINT NOT NULL,
  `quest_id` BIGINT NOT NULL CHECK(quest_id BETWEEN 1 AND 29999),
  `daily_period` BIGINT NOT NULL DEFAULT 0 CHECK(daily_period=0 OR daily_period BETWEEN 19000101 AND 99991231),
  `answer` BIGINT CHECK(answer BETWEEN 0 AND 254),
  PRIMARY KEY (`character_id`, `quest_id`),
  FOREIGN KEY (`character_id`) REFERENCES `characters` (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_quest_drop_receipts` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `event_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(event_id)=32 AND event_id NOT REGEXP BINARY '[^0-9a-f]'),
  `before_revision` BIGINT NOT NULL CHECK(before_revision>=0),
  `revision` BIGINT NOT NULL CHECK(revision=before_revision+1),
  `plan_snapshot` LONGTEXT NOT NULL CHECK(json_valid(plan_snapshot)),
  `changed_items` LONGTEXT NOT NULL CHECK(json_valid(changed_items) AND LOWER(JSON_TYPE(changed_items))='array'),
  PRIMARY KEY (`character_id`, `event_id`),
  FOREIGN KEY (`character_id`, `event_id`) REFERENCES `character_dungeon_growth_receipts` (`character_id`, `event_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_completed_quests` (
  `account` VARCHAR(160) NOT NULL,
  `quest_id` BIGINT NOT NULL CHECK(quest_id BETWEEN 1 AND 29999),
  `character_id` BIGINT,
  `acceptance_id` LONGTEXT NOT NULL CHECK(CHAR_LENGTH(acceptance_id)=32 AND acceptance_id NOT REGEXP BINARY '[^0-9a-f]' AND acceptance_id<>'00000000000000000000000000000000'),
  `daily_period` BIGINT NOT NULL DEFAULT 0 CHECK(daily_period=0 OR daily_period BETWEEN 19000101 AND 99991231),
  `answer` BIGINT CHECK(answer BETWEEN 0 AND 254),
  PRIMARY KEY (`account`, `quest_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`),
  FOREIGN KEY (`account`) REFERENCES `accounts` (`account_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_skills` (
  `character_id` BIGINT NOT NULL,
  `skill_id` BIGINT NOT NULL CHECK(skill_id BETWEEN 0 AND 65535),
  `level` BIGINT NOT NULL CHECK(level BETWEEN 1 AND 255),
  PRIMARY KEY (`character_id`, `skill_id`),
  FOREIGN KEY (`character_id`) REFERENCES `characters` (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_active_main_quests` (
  `character_id` BIGINT NOT NULL,
  `slot` BIGINT NOT NULL CHECK(slot BETWEEN 0 AND 29),
  `quest_id` BIGINT NOT NULL CHECK(quest_id BETWEEN 1 AND 29999),
  `condition_state` BIGINT NOT NULL DEFAULT 0 CHECK(condition_state BETWEEN 0 AND 4294967295),
  `acceptance_id` VARCHAR(160) NOT NULL DEFAULT '00000000000000000000000000000000' CHECK(CHAR_LENGTH(acceptance_id)=32 AND acceptance_id NOT REGEXP BINARY '[^0-9a-f]'),
  PRIMARY KEY (`character_id`, `slot`),
  FOREIGN KEY (`character_id`) REFERENCES `characters` (`id`),
  `__u_character_active_quest_acceptance_0` BIGINT GENERATED ALWAYS AS (IF(acceptance_id<>'00000000000000000000000000000000', `character_id`, NULL)) VIRTUAL,
  `__u_character_active_quest_acceptance_1` VARCHAR(160) GENERATED ALWAYS AS (IF(acceptance_id<>'00000000000000000000000000000000', `acceptance_id`, NULL)) VIRTUAL,
  UNIQUE KEY `character_active_quest_acceptance` (`__u_character_active_quest_acceptance_0`, `__u_character_active_quest_acceptance_1`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_quest_daily_clear` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `quest_id` BIGINT NOT NULL CHECK(quest_id IN(13200,8683)),
  `day` BIGINT NOT NULL CHECK(day BETWEEN 19000101 AND 99991231),
  `event_id` LONGTEXT NOT NULL CHECK(CHAR_LENGTH(event_id)=32 AND event_id NOT REGEXP BINARY '[^0-9a-f]'),
  `revision` BIGINT NOT NULL CHECK(revision>0),
  PRIMARY KEY (`character_id`, `quest_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_quest_clear_receipts` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `acceptance_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(acceptance_id)=32 AND acceptance_id NOT REGEXP BINARY '[^0-9a-f]' AND acceptance_id<>'00000000000000000000000000000000'),
  `quest_id` BIGINT NOT NULL CHECK(quest_id BETWEEN 1 AND 29999),
  `quest_slot` BIGINT NOT NULL CHECK(quest_slot BETWEEN 0 AND 29),
  `event_id` LONGTEXT NOT NULL,
  `instance_id` LONGTEXT NOT NULL,
  `task_attempt` BIGINT NOT NULL CHECK(task_attempt>0),
  `epoch` BIGINT NOT NULL CHECK(epoch>0),
  `dungeon_id` BIGINT NOT NULL,
  `map_id` BIGINT NOT NULL,
  `generation` BIGINT NOT NULL CHECK(generation>0),
  `revision` BIGINT NOT NULL CHECK(revision>0),
  `source_type` LONGTEXT NOT NULL CHECK(source_type IN('MonsterDeath','PassiveObject')),
  `growth_event_id` VARCHAR(160),
  `scene_operation_id` VARCHAR(160),
  CHECK((source_type='MonsterDeath' AND growth_event_id=event_id AND growth_event_id IS NOT NULL AND scene_operation_id IS NULL) OR (source_type='PassiveObject' AND scene_operation_id=event_id AND scene_operation_id IS NOT NULL AND growth_event_id IS NULL)),
  PRIMARY KEY (`character_id`, `acceptance_id`),
  FOREIGN KEY (`character_id`, `growth_event_id`) REFERENCES `character_dungeon_growth_receipts` (`character_id`, `event_id`),
  FOREIGN KEY (`character_id`, `scene_operation_id`) REFERENCES `character_dungeon_scene_clear_receipts` (`character_id`, `operation_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`),
  KEY `__fk_ref_0` (`character_id`, `acceptance_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_dungeon_scene_clear_receipts` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `operation_id` VARCHAR(160) NOT NULL,
  `source_type` LONGTEXT NOT NULL CHECK(source_type='PassiveObject'),
  `instance_id` VARCHAR(160) NOT NULL,
  `quest_id` BIGINT NOT NULL CHECK(quest_id BETWEEN 0 AND 29999),
  `task_attempt` BIGINT NOT NULL CHECK(task_attempt>0),
  `before_epoch` BIGINT NOT NULL CHECK(before_epoch>0),
  `epoch` BIGINT NOT NULL CHECK(epoch=before_epoch+1),
  `dungeon_id` BIGINT NOT NULL CHECK(dungeon_id>0),
  `map_id` BIGINT NOT NULL CHECK(map_id>0),
  `template_id` BIGINT NOT NULL CHECK(template_id>0),
  `source_ordinal` BIGINT NOT NULL CHECK(source_ordinal>=0),
  `fingerprint` LONGTEXT NOT NULL CHECK(CHAR_LENGTH(fingerprint)=64),
  `death_events` LONGBLOB NOT NULL CHECK(1=1 AND OCTET_LENGTH(death_events)%16=0),
  `generation` BIGINT NOT NULL CHECK(generation>0),
  `revision` BIGINT NOT NULL CHECK(revision>0),
  PRIMARY KEY (`character_id`, `operation_id`),
  UNIQUE (`character_id`, `instance_id`),
  FOREIGN KEY (`character_id`, `operation_id`) REFERENCES `character_quest_lifecycle_receipts` (`character_id`, `operation_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`),
  KEY `__fk_ref_0` (`character_id`, `operation_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_quest_completion_receipts` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `acceptance_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(acceptance_id)=32 AND acceptance_id NOT REGEXP BINARY '[^0-9a-f]' AND acceptance_id<>'00000000000000000000000000000000'),
  `quest_id` BIGINT NOT NULL CHECK(quest_id BETWEEN 1 AND 29999),
  `event_id` LONGTEXT,
  `instance_id` LONGTEXT,
  `task_attempt` BIGINT CHECK(task_attempt>0),
  `epoch` BIGINT CHECK(epoch>0),
  `generation` BIGINT NOT NULL CHECK(generation>0),
  `rule_id` LONGTEXT NOT NULL,
  `resource_source` LONGTEXT NOT NULL,
  `quest_source` LONGTEXT NOT NULL,
  `native_index` BIGINT NOT NULL CHECK(native_index>=0),
  `base_experience` BIGINT NOT NULL CHECK(base_experience>=0),
  `raw_additional_percent` BIGINT NOT NULL,
  `difficulty_key` LONGTEXT NOT NULL,
  `difficulty_weight` BIGINT NOT NULL CHECK(difficulty_weight>=0),
  `experience_amount` BIGINT NOT NULL CHECK(experience_amount BETWEEN 0 AND 2147483647),
  `gold_amount` BIGINT NOT NULL CHECK(gold_amount BETWEEN 0 AND 2147483647),
  `before_level` BIGINT NOT NULL CHECK(before_level BETWEEN 1 AND 95),
  `after_level` BIGINT NOT NULL CHECK(after_level BETWEEN before_level AND 95),
  `before_experience` BIGINT NOT NULL CHECK(before_experience>=0),
  `after_experience` BIGINT NOT NULL CHECK(after_experience>=before_experience AND after_experience<=before_experience+experience_amount),
  `before_revision` BIGINT NOT NULL CHECK(before_revision>=0),
  `revision` BIGINT NOT NULL CHECK(revision=before_revision+1),
  `rewards` LONGTEXT NOT NULL CHECK(json_valid(rewards) AND LOWER(JSON_TYPE(rewards))='array' AND JSON_LENGTH(rewards)<=255),
  `clear_acceptance_id` VARCHAR(160),
  `condition_type` BIGINT NOT NULL DEFAULT 3 CHECK(condition_type IN(0,1,2,3,4,5,6,7,8,9,10,11,12,13,14,15,16,17,18,19,20,21,22,23,24,25,26,27,28,29,30,31,32,33,34,35,36,37,38,39,40,41,42,43,44,45,46,47,48,49,52,53,54,55,56,57,58,59,60,62,63,64,65,66,67,68,69,70,71)),
  `selector` BIGINT NOT NULL DEFAULT 65535 CHECK(selector BETWEEN 0 AND 65535),
  `multiplier` BIGINT NOT NULL DEFAULT 1 CHECK(multiplier BETWEEN 1 AND 65535),
  `consumed` LONGTEXT NOT NULL DEFAULT '[]' CHECK(json_valid(consumed) AND LOWER(JSON_TYPE(consumed))='array' AND JSON_LENGTH(consumed)<=255),
  `changed_items` LONGTEXT NOT NULL DEFAULT '[]' CHECK(json_valid(changed_items) AND LOWER(JSON_TYPE(changed_items))='array'),
  `plan_snapshot` LONGTEXT CHECK(plan_snapshot IS NULL OR (json_valid(plan_snapshot) AND LOWER(JSON_TYPE(plan_snapshot))='object')),
  CHECK((condition_type IN(1,3,45) AND (condition_type<>45 OR (clear_acceptance_id IS NOT NULL AND plan_snapshot IS NOT NULL)) AND clear_acceptance_id=acceptance_id AND event_id IS NOT NULL AND instance_id IS NOT NULL AND task_attempt IS NOT NULL AND epoch IS NOT NULL) OR (condition_type IN(0,2,4,5,6,7,8,9,10,11,12,13,14,15,16,17,18,19,20,21,22,23,24,25,26,27,28,29,30,31,32,33,34,35,36,37,38,39,40,41,42,43,44,46,47,48,49,52,53,54,55,56,57,58,59,60,62,63,64,65,66,67,68,69,70,71) AND clear_acceptance_id IS NULL AND event_id IS NULL AND instance_id IS NULL AND task_attempt IS NULL AND epoch IS NULL AND plan_snapshot IS NOT NULL)),
  PRIMARY KEY (`character_id`, `acceptance_id`),
  FOREIGN KEY (`character_id`, `clear_acceptance_id`) REFERENCES `character_quest_clear_receipts` (`character_id`, `acceptance_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`),
  KEY `__fk_ref_0` (`character_id`, `acceptance_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_skill_points` (
  `character_id` BIGINT NOT NULL,
  `context` BIGINT NOT NULL CHECK(context BETWEEN 0 AND 1),
  `sp` BIGINT NOT NULL CHECK(sp BETWEEN 0 AND 65535),
  `tp` BIGINT NOT NULL CHECK(tp BETWEEN 0 AND 65535),
  PRIMARY KEY (`character_id`, `context`),
  FOREIGN KEY (`character_id`) REFERENCES `characters` (`id`),
  KEY `__fk_ref_0` (`character_id`, `context`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_skill_bindings` (
  `character_id` BIGINT NOT NULL,
  `context` BIGINT NOT NULL CHECK(context BETWEEN 0 AND 1),
  `slot` BIGINT NOT NULL CHECK(slot BETWEEN 0 AND 254),
  `skill_id` BIGINT NOT NULL CHECK(skill_id BETWEEN 0 AND 65535),
  `level` BIGINT NOT NULL CHECK(level BETWEEN 1 AND 255),
  PRIMARY KEY (`character_id`, `context`, `skill_id`),
  UNIQUE (`character_id`, `context`, `slot`),
  FOREIGN KEY (`character_id`, `context`) REFERENCES `character_skill_points` (`character_id`, `context`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `inventory_audit_log` (
  `audit_id` BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY,
  `created_at` LONGTEXT NOT NULL DEFAULT (DATE_FORMAT(UTC_TIMESTAMP(), '%Y-%m-%d %H:%i:%s')),
  `account` LONGTEXT NOT NULL,
  `character_id` BIGINT NOT NULL,
  `generation` BIGINT NOT NULL,
  `action_name` LONGTEXT NOT NULL,
  `list_type` BIGINT NOT NULL,
  `slot_index` BIGINT NOT NULL,
  `item_uid_before` BIGINT,
  `item_uid_after` BIGINT,
  `item_id_before` BIGINT,
  `item_id_after` BIGINT,
  `value_before` BIGINT,
  `value_after` BIGINT,
  `item_kind_before` BIGINT,
  `item_kind_after` BIGINT,
  `count_before` BIGINT NOT NULL,
  `count_after` BIGINT NOT NULL,
  `count_delta` BIGINT NOT NULL,
  `core_hash_before` LONGTEXT,
  `core_hash_after` LONGTEXT
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_wallets` (
  `character_slots` BIGINT NOT NULL DEFAULT 32 CHECK(character_slots BETWEEN 32 AND 62),
  `account` VARCHAR(160) PRIMARY KEY,
  `revision` BIGINT NOT NULL DEFAULT 0 CHECK(revision>=0),
  `rental_points` BIGINT NOT NULL DEFAULT 0 CHECK(rental_points BETWEEN 0 AND 2147483647),
  `mileage` BIGINT NOT NULL DEFAULT 0 CHECK(mileage BETWEEN 0 AND 2147483647),
  `seria_luck` BIGINT NOT NULL DEFAULT 0 CHECK(seria_luck BETWEEN 0 AND 8),
  `premium_contracts` LONGTEXT NOT NULL DEFAULT '{}' CHECK(json_valid(premium_contracts) AND LOWER(JSON_TYPE(premium_contracts))='object'),
  `mileage_cash_earned` BIGINT NOT NULL DEFAULT 0 CHECK(mileage_cash_earned BETWEEN 0 AND 2147483647),
  `mileage_shop_purchases` LONGTEXT NOT NULL DEFAULT '{}' CHECK(json_valid(mileage_shop_purchases) AND LOWER(JSON_TYPE(mileage_shop_purchases))='object'),
  KEY `__fk_ref_0` (`account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_currency_balances` (
  `account` VARCHAR(160) NOT NULL,
  `currency_kind` BIGINT NOT NULL CHECK(currency_kind BETWEEN 3 AND 17),
  `balance` BIGINT NOT NULL CHECK(balance BETWEEN 1 AND 2147483647),
  PRIMARY KEY (`account`, `currency_kind`),
  FOREIGN KEY (`account`) REFERENCES `account_wallets` (`account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `currency_audit_log` (
  `audit_id` BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY,
  `created_at` LONGTEXT NOT NULL DEFAULT (DATE_FORMAT(UTC_TIMESTAMP(), '%Y-%m-%d %H:%i:%s')),
  `account` LONGTEXT NOT NULL,
  `character_id` BIGINT NOT NULL,
  `generation` BIGINT NOT NULL,
  `action_name` LONGTEXT NOT NULL,
  `currency_kind` BIGINT NOT NULL,
  `account_scope` BIGINT NOT NULL,
  `balance_before` BIGINT NOT NULL,
  `balance_after` BIGINT NOT NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_client_settings` (
  `account` VARCHAR(160) NOT NULL PRIMARY KEY,
  `game_options` LONGBLOB NOT NULL CHECK(1=1 AND OCTET_LENGTH(game_options)=204),
  FOREIGN KEY (`account`) REFERENCES `accounts` (`account_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_client_settings` (
  `character_id` BIGINT PRIMARY KEY,
  `account` VARCHAR(160) NOT NULL,
  `character_options` LONGBLOB NOT NULL CHECK(1=1 AND OCTET_LENGTH(character_options)=512),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_game_settings` (
  `character_id` BIGINT PRIMARY KEY,
  `account` VARCHAR(160) NOT NULL,
  `game_options` LONGBLOB NOT NULL CHECK(1=1 AND OCTET_LENGTH(game_options)=204),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_quest_skip_receipts` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `acceptance_id` VARCHAR(160) CHECK(CHAR_LENGTH(acceptance_id)=32 AND acceptance_id NOT REGEXP BINARY '[^0-9a-f]' AND acceptance_id<>'00000000000000000000000000000000'),
  `parent_key` BIGINT CHECK(parent_key BETWEEN 0 AND 2147483647),
  `question_quest` BIGINT CHECK(question_quest BETWEEN 1 AND 29999),
  `before_revision` BIGINT NOT NULL CHECK(before_revision>=0),
  `revision` BIGINT NOT NULL CHECK(revision=before_revision+1),
  `plan_snapshot` LONGTEXT NOT NULL CHECK(json_valid(plan_snapshot) AND LOWER(JSON_TYPE(plan_snapshot))='object'),
  `operation_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(operation_id)=32 AND operation_id NOT REGEXP BINARY '[^0-9a-f]' AND operation_id<>'00000000000000000000000000000000'),
  `operation_kind` LONGTEXT NOT NULL CHECK(operation_kind IN('QuickClear','Manual','Ticket')),
  CHECK((operation_kind='QuickClear' AND acceptance_id IS NOT NULL AND operation_id=acceptance_id AND parent_key IS NOT NULL AND question_quest IS NOT NULL) OR (operation_kind IN('Manual','Ticket') AND acceptance_id IS NULL AND parent_key IS NULL AND question_quest IS NULL)),
  PRIMARY KEY (`character_id`, `operation_id`),
  UNIQUE (`character_id`, `acceptance_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_quest_lifecycle_receipts` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `operation_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(operation_id)=32 AND operation_id NOT REGEXP BINARY '[^0-9a-f]' AND operation_id<>'00000000000000000000000000000000'),
  `action` LONGTEXT NOT NULL CHECK(action IN ('Accept','Giveup','Condition')),
  `quest_id` BIGINT NOT NULL CHECK(quest_id BETWEEN 0 AND 29999 AND (quest_id<>0 OR (action='Condition' AND scene_event IS NOT NULL AND before_active=after_active AND changed_items='[]'))),
  `acceptance_id` LONGTEXT NOT NULL CHECK(CHAR_LENGTH(acceptance_id)=32 AND acceptance_id NOT REGEXP BINARY '[^0-9a-f]' AND ((quest_id=0 AND acceptance_id='00000000000000000000000000000000') OR (quest_id<>0 AND acceptance_id<>'00000000000000000000000000000000'))),
  `before_revision` BIGINT NOT NULL CHECK(before_revision>=0),
  `revision` BIGINT NOT NULL CHECK(revision=before_revision+1),
  `before_active` LONGTEXT NOT NULL CHECK(json_valid(before_active) AND LOWER(JSON_TYPE(before_active))='array'),
  `after_active` LONGTEXT NOT NULL CHECK(json_valid(after_active) AND LOWER(JSON_TYPE(after_active))='array'),
  `changed_items` LONGTEXT NOT NULL CHECK(json_valid(changed_items) AND LOWER(JSON_TYPE(changed_items))='array'),
  `scene_event` LONGTEXT CHECK(scene_event IS NULL OR json_valid(scene_event)),
  `before_completed` LONGTEXT CHECK(before_completed IS NULL OR (json_valid(before_completed) AND LOWER(JSON_TYPE(before_completed))='array')),
  `after_completed` LONGTEXT CHECK(after_completed IS NULL OR (json_valid(after_completed) AND LOWER(JSON_TYPE(after_completed))='array')),
  PRIMARY KEY (`character_id`, `operation_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`),
  KEY `__fk_ref_0` (`character_id`, `operation_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_cargo` (
  `account` VARCHAR(160) PRIMARY KEY,
  `revision` BIGINT NOT NULL DEFAULT 0 CHECK(revision>=0),
  `capacity` BIGINT NOT NULL DEFAULT 0 CHECK(capacity BETWEEN 0 AND 240),
  `gold` BIGINT NOT NULL DEFAULT 0 CHECK(gold BETWEEN 0 AND 2147483647),
  `inventory_items_revision` BIGINT NOT NULL DEFAULT 0 CHECK(inventory_items_revision>=0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_inventory_items` (
  `item_uid` BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY,
  `character_id` BIGINT,
  `account` VARCHAR(160) NOT NULL,
  `owner_character_id` BIGINT GENERATED ALWAYS AS (COALESCE(character_id,0)) STORED,
  `item_core` LONGTEXT NOT NULL CHECK(json_valid(item_core)),
  `created_at` LONGTEXT NOT NULL DEFAULT (DATE_FORMAT(UTC_TIMESTAMP(), '%Y-%m-%d %H:%i:%s')),
  `updated_at` LONGTEXT NOT NULL DEFAULT (DATE_FORMAT(UTC_TIMESTAMP(), '%Y-%m-%d %H:%i:%s')),
  UNIQUE (`account`, `owner_character_id`, `item_uid`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`),
  KEY `__fk_ref_0` (`account`, `owner_character_id`, `item_uid`),
  KEY `__fk_ref_1` (`item_uid`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `cargo_audit_log` (
  `audit_id` BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY,
  `created_at` LONGTEXT NOT NULL DEFAULT (DATE_FORMAT(UTC_TIMESTAMP(), '%Y-%m-%d %H:%i:%s')),
  `account` LONGTEXT NOT NULL,
  `character_id` BIGINT NOT NULL,
  `generation` BIGINT NOT NULL,
  `action_name` LONGTEXT NOT NULL,
  `personal_capacity_before` BIGINT NOT NULL,
  `personal_capacity_after` BIGINT NOT NULL,
  `account_capacity_before` BIGINT NOT NULL,
  `account_capacity_after` BIGINT NOT NULL,
  `account_gold_before` BIGINT NOT NULL,
  `account_gold_after` BIGINT NOT NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `shop_purchase_counts` (
  `account` VARCHAR(160) NOT NULL,
  `character_id` BIGINT NOT NULL CHECK(character_id BETWEEN 0 AND 65535),
  `npc_id` BIGINT NOT NULL CHECK(npc_id>=0),
  `item_id` BIGINT NOT NULL CHECK(item_id>0),
  `reset_daily` BIGINT NOT NULL CHECK(reset_daily IN (0,1)),
  `day` BIGINT NOT NULL CHECK(day>=0),
  `count` BIGINT NOT NULL CHECK(count BETWEEN 1 AND 2147483647),
  PRIMARY KEY (`account`, `character_id`, `npc_id`, `item_id`, `reset_daily`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_epic_books` (
  `account` VARCHAR(160) PRIMARY KEY,
  `revision` BIGINT NOT NULL CHECK(revision>=1),
  `order_hash` LONGTEXT NOT NULL CHECK(CHAR_LENGTH(order_hash)=64),
  `counts` LONGTEXT NOT NULL CHECK(json_valid(counts) AND LOWER(JSON_TYPE(counts))='array')
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `epic_piece_audit_log` (
  `audit_id` BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY,
  `created_at` LONGTEXT NOT NULL DEFAULT (DATE_FORMAT(UTC_TIMESTAMP(), '%Y-%m-%d %H:%i:%s')),
  `account` LONGTEXT NOT NULL,
  `character_id` BIGINT NOT NULL,
  `generation` BIGINT NOT NULL,
  `action_name` LONGTEXT NOT NULL,
  `order_hash` LONGTEXT NOT NULL,
  `piece_index` BIGINT NOT NULL CHECK(piece_index>=0),
  `count_before` BIGINT NOT NULL CHECK(count_before BETWEEN 0 AND 2147483647),
  `count_after` BIGINT NOT NULL CHECK(count_after BETWEEN 0 AND 2147483647)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `inventory_avatar_details` (
  `item_uid` BIGINT PRIMARY KEY CHECK(item_uid BETWEEN 1 AND 2147483647),
  `detail` LONGTEXT NOT NULL CHECK(json_valid(detail) AND LOWER(JSON_TYPE(detail))='object'),
  FOREIGN KEY (`item_uid`) REFERENCES `character_inventory_items` (`item_uid`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `inventory_creature_details` (
  `item_uid` BIGINT PRIMARY KEY CHECK(item_uid BETWEEN 1 AND 2147483647),
  `detail` LONGTEXT NOT NULL CHECK(json_valid(detail) AND LOWER(JSON_TYPE(detail))='object'),
  FOREIGN KEY (`item_uid`) REFERENCES `character_inventory_items` (`item_uid`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_inventory_slots` (
  `character_id` BIGINT,
  `account` VARCHAR(160) NOT NULL,
  `list_type` BIGINT NOT NULL CHECK(list_type IN (0,1,2,3,7,12,38,45,46)),
  `owner_character_id` BIGINT GENERATED ALWAYS AS (COALESCE(character_id,0)) STORED,
  `slot_index` BIGINT NOT NULL CHECK(slot_index BETWEEN 0 AND 351 OR (list_type=1 AND slot_index BETWEEN 352 AND 419)),
  `item_uid` BIGINT NOT NULL UNIQUE,
  CHECK((list_type=12 AND character_id IS NULL AND slot_index<240) OR (list_type=45 AND character_id IS NULL AND slot_index<50) OR (list_type NOT IN(12,45) AND character_id IS NOT NULL AND (list_type<>2 OR slot_index<264))),
  CHECK(list_type<>1 OR slot_index<420),
  CHECK(list_type<>7 OR slot_index<240),
  CHECK(list_type<>38 OR slot_index<98),
  UNIQUE (`character_id`, `list_type`, `slot_index`),
  FOREIGN KEY (`account`, `owner_character_id`, `item_uid`) REFERENCES `character_inventory_items` (`account`, `owner_character_id`, `item_uid`) ON DELETE CASCADE,
  `__u_account_cargo_slot_0` VARCHAR(160) GENERATED ALWAYS AS (IF(list_type=12, `account`, NULL)) VIRTUAL,
  `__u_account_cargo_slot_1` BIGINT GENERATED ALWAYS AS (IF(list_type=12, `slot_index`, NULL)) VIRTUAL,
  UNIQUE KEY `account_cargo_slot` (`__u_account_cargo_slot_0`, `__u_account_cargo_slot_1`),
  `__u_account_common45_slot_0` VARCHAR(160) GENERATED ALWAYS AS (IF(list_type=45, `account`, NULL)) VIRTUAL,
  `__u_account_common45_slot_1` BIGINT GENERATED ALWAYS AS (IF(list_type=45, `slot_index`, NULL)) VIRTUAL,
  UNIQUE KEY `account_common45_slot` (`__u_account_common45_slot_0`, `__u_account_common45_slot_1`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `mailbox_messages` (
  `mail_id` BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY,
  `revision` BIGINT NOT NULL DEFAULT 0 CHECK(revision>=0),
  `recipient_id` BIGINT NOT NULL,
  `recipient_account` VARCHAR(160) NOT NULL,
  `sender_id` BIGINT NOT NULL CHECK(sender_id BETWEEN 0 AND 65535),
  `sender_name` LONGTEXT NOT NULL,
  `body` LONGTEXT NOT NULL,
  `gold` BIGINT NOT NULL CHECK(gold BETWEEN 0 AND 2147483647),
  `created_at` BIGINT NOT NULL CHECK(created_at>=0),
  `expires_at` BIGINT,
  `state` BIGINT NOT NULL DEFAULT 1 CHECK(state BETWEEN 0 AND 3),
  `system_mail` BIGINT NOT NULL CHECK(system_mail IN (0,1)),
  `delivery_key` VARCHAR(160) UNIQUE,
  `delivery_content` LONGTEXT,
  FOREIGN KEY (`recipient_id`, `recipient_account`) REFERENCES `characters` (`id`, `account`),
  CHECK(expires_at IS NULL OR expires_at>created_at),
  CHECK((system_mail=0 AND delivery_key IS NULL AND delivery_content IS NULL) OR (system_mail=1 AND delivery_key IS NOT NULL AND delivery_content IS NOT NULL)),
  KEY `__fk_ref_0` (`mail_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `mailbox_attachments` (
  `attachment_id` BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY,
  `mail_id` BIGINT NOT NULL,
  `ordinal` BIGINT NOT NULL CHECK(ordinal BETWEEN 0 AND 9),
  `item_uid` BIGINT UNIQUE,
  `source_uid` BIGINT NOT NULL CHECK(source_uid>=0),
  `source_list` BIGINT NOT NULL,
  `source_slot` BIGINT NOT NULL,
  `claimed` BIGINT NOT NULL DEFAULT 0 CHECK(claimed IN (0,1)),
  UNIQUE (`mail_id`, `ordinal`),
  CHECK((claimed=0 AND item_uid IS NOT NULL) OR (claimed=1 AND item_uid IS NULL)),
  FOREIGN KEY (`mail_id`) REFERENCES `mailbox_messages` (`mail_id`),
  FOREIGN KEY (`item_uid`) REFERENCES `character_inventory_items` (`item_uid`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `mailbox_sent_gold` (
  `character_id` BIGINT PRIMARY KEY,
  `day` BIGINT NOT NULL,
  `amount` BIGINT NOT NULL CHECK(amount BETWEEN 0 AND 9223372036854775807),
  FOREIGN KEY (`character_id`) REFERENCES `characters` (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `mailbox_audit_log` (
  `audit_id` BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY,
  `mail_id` BIGINT NOT NULL,
  `account` LONGTEXT NOT NULL,
  `character_id` BIGINT NOT NULL,
  `generation` BIGINT NOT NULL,
  `action_name` LONGTEXT NOT NULL,
  `created_at` BIGINT NOT NULL,
  `assets` LONGTEXT NOT NULL CHECK(json_valid(assets)),
  FOREIGN KEY (`mail_id`) REFERENCES `mailbox_messages` (`mail_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_dungeon_growth_receipts` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `event_id` VARCHAR(160) NOT NULL,
  `instance_id` VARCHAR(160) NOT NULL,
  `quest_id` BIGINT NOT NULL CHECK(quest_id>=0),
  `task_attempt` BIGINT NOT NULL CHECK(task_attempt>0),
  `epoch` BIGINT NOT NULL CHECK(epoch>0),
  `map_id` BIGINT NOT NULL,
  `monster_key` BIGINT NOT NULL CHECK(monster_key BETWEEN 0 AND 65535),
  `combat_sequence` BIGINT NOT NULL CHECK(combat_sequence>0),
  `generation` BIGINT NOT NULL CHECK(generation>0),
  `amount` BIGINT NOT NULL CHECK(amount>=0),
  `rule_id` LONGTEXT NOT NULL,
  `resource_source` LONGTEXT NOT NULL,
  `monster_id` BIGINT NOT NULL,
  `monster_level` BIGINT NOT NULL CHECK(monster_level BETWEEN 1 AND 255),
  `before_level` BIGINT NOT NULL CHECK(before_level BETWEEN 1 AND 95),
  `after_level` BIGINT NOT NULL CHECK(after_level BETWEEN before_level AND 95),
  `before_experience` BIGINT NOT NULL CHECK(before_experience>=0),
  `after_experience` BIGINT NOT NULL CHECK(after_experience>=before_experience AND after_experience<=before_experience+amount),
  `revision` BIGINT NOT NULL CHECK(revision>0),
  `proficiency_gain` BIGINT NOT NULL DEFAULT 0 CHECK(proficiency_gain BETWEEN 0 AND 4294967295),
  PRIMARY KEY (`character_id`, `event_id`),
  UNIQUE (`character_id`, `instance_id`, `monster_key`),
  UNIQUE (`character_id`, `instance_id`, `combat_sequence`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`),
  KEY `__fk_ref_0` (`character_id`, `event_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_fatigue` (
  `character_id` BIGINT PRIMARY KEY,
  `account` VARCHAR(160) NOT NULL,
  `used` BIGINT NOT NULL CHECK(used BETWEEN 0 AND maximum),
  `maximum` BIGINT NOT NULL CHECK(maximum BETWEEN 1 AND 65535),
  `used_maximum` BIGINT NOT NULL CHECK(used_maximum BETWEEN 0 AND 65535),
  `remaining` BIGINT NOT NULL CHECK(remaining BETWEEN 0 AND maximum),
  `context_auxiliary` BIGINT NOT NULL CHECK(context_auxiliary BETWEEN 0 AND 65535),
  `selection_auxiliary` BIGINT NOT NULL CHECK(selection_auxiliary BETWEEN 0 AND 65535),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`),
  KEY `__fk_ref_0` (`character_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_dungeon_fatigue_receipts` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `instance_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(instance_id)=32),
  `task_attempt` BIGINT NOT NULL CHECK(task_attempt>0),
  `map_id` BIGINT NOT NULL CHECK(map_id>0),
  `epoch` BIGINT NOT NULL CHECK(epoch>0),
  `generation` BIGINT NOT NULL CHECK(generation>0),
  `rule_id` LONGTEXT NOT NULL,
  `before_revision` BIGINT NOT NULL CHECK(before_revision>=0),
  `revision` BIGINT NOT NULL CHECK(revision=before_revision+1),
  `before_state` LONGTEXT NOT NULL CHECK(json_valid(before_state) AND LOWER(JSON_TYPE(before_state))='object'),
  `after_state` LONGTEXT NOT NULL CHECK(json_valid(after_state) AND LOWER(JSON_TYPE(after_state))='object'),
  PRIMARY KEY (`character_id`, `instance_id`, `map_id`),
  UNIQUE (`character_id`, `task_attempt`, `map_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_skill_point_sources` (
  `character_id` BIGINT PRIMARY KEY,
  `bonus_sp` BIGINT NOT NULL CHECK(bonus_sp BETWEEN 0 AND 65535),
  FOREIGN KEY (`character_id`) REFERENCES `characters` (`id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_expert_contracts` (
  `account` VARCHAR(160) PRIMARY KEY,
  `expires_at` BIGINT NOT NULL CHECK(expires_at>=0),
  FOREIGN KEY (`account`) REFERENCES `accounts` (`account_id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_dungeon_settlement_receipts` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `event_id` VARCHAR(160) NOT NULL,
  `instance_id` VARCHAR(160) NOT NULL,
  `quest_id` BIGINT NOT NULL CHECK(quest_id>=0),
  `task_attempt` BIGINT NOT NULL CHECK(task_attempt>0),
  `epoch` BIGINT NOT NULL CHECK(epoch>0),
  `dungeon_id` BIGINT NOT NULL CHECK(dungeon_id>0),
  `map_id` BIGINT NOT NULL,
  `death_events` LONGBLOB NOT NULL CHECK(1=1 AND OCTET_LENGTH(death_events)%16=0),
  `report_body` LONGBLOB NOT NULL CHECK(1=1 AND OCTET_LENGTH(report_body) BETWEEN 1 AND 4096),
  `generation` BIGINT NOT NULL CHECK(generation>0),
  `base_experience` BIGINT NOT NULL CHECK(base_experience BETWEEN 0 AND 4294967295),
  `rank_experience` BIGINT NOT NULL CHECK(rank_experience BETWEEN 0 AND 4294967295),
  `total_experience` BIGINT NOT NULL CHECK(total_experience BETWEEN 0 AND 4294967295 AND total_experience=base_experience+rank_experience+growth_contract_experience+potion_experience+adventure_experience+other_bonus_experience),
  `rank_bonus_index` BIGINT NOT NULL CHECK(rank_bonus_index BETWEEN -1 AND 4),
  `rule_id` LONGTEXT NOT NULL,
  `resource_source` LONGTEXT NOT NULL,
  `before_level` BIGINT NOT NULL CHECK(before_level BETWEEN 1 AND 95),
  `after_level` BIGINT NOT NULL CHECK(after_level BETWEEN before_level AND 95),
  `before_experience` BIGINT NOT NULL CHECK(before_experience>=0),
  `after_experience` BIGINT NOT NULL CHECK(after_experience>=before_experience AND after_experience<=before_experience+total_experience),
  `revision` BIGINT NOT NULL CHECK(revision>0),
  `scene_operation_id` VARCHAR(160),
  `growth_contract_experience` BIGINT NOT NULL DEFAULT 0 CHECK(growth_contract_experience BETWEEN 0 AND 4294967295),
  `potion_experience` BIGINT NOT NULL DEFAULT 0 CHECK(potion_experience BETWEEN 0 AND 4294967295),
  `adventure_experience` BIGINT NOT NULL DEFAULT 0 CHECK(adventure_experience BETWEEN 0 AND 4294967295),
  `other_bonus_experience` BIGINT NOT NULL DEFAULT 0 CHECK(other_bonus_experience BETWEEN 0 AND 4294967295),
  `bonus_json` LONGTEXT NOT NULL DEFAULT '[]' CHECK(json_valid(bonus_json) AND LOWER(JSON_TYPE(bonus_json))='array'),
  `proficiency_gain` BIGINT NOT NULL DEFAULT 0 CHECK(proficiency_gain BETWEEN 0 AND 4294967295),
  CHECK(OCTET_LENGTH(death_events)>0 OR scene_operation_id IS NOT NULL),
  PRIMARY KEY (`character_id`, `event_id`),
  UNIQUE (`character_id`, `instance_id`),
  FOREIGN KEY (`character_id`, `scene_operation_id`) REFERENCES `character_dungeon_scene_clear_receipts` (`character_id`, `operation_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`),
  KEY `__fk_ref_0` (`character_id`, `instance_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_card_memberships` (
  `account` VARCHAR(160) PRIMARY KEY,
  `black_diamond_expires` BIGINT NOT NULL DEFAULT 0 CHECK(black_diamond_expires>=0),
  `gold_card_expires` BIGINT NOT NULL DEFAULT 0 CHECK(gold_card_expires>=0),
  `revision` BIGINT NOT NULL DEFAULT 0 CHECK(revision>=0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_gold_card_uses` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `service_day` BIGINT NOT NULL,
  `used` BIGINT NOT NULL CHECK(used BETWEEN 0 AND 10),
  PRIMARY KEY (`character_id`, `service_day`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_dungeon_card_options` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `instance_id` VARCHAR(160) NOT NULL,
  `options_json` LONGTEXT NOT NULL CHECK(json_valid(options_json) AND LOWER(JSON_TYPE(options_json))='object'),
  `black_diamond_reward_json` LONGTEXT CHECK(black_diamond_reward_json IS NULL OR json_valid(black_diamond_reward_json)),
  `bonus_mail_id` BIGINT,
  `paid_reward_json` LONGTEXT CHECK(paid_reward_json IS NULL OR json_valid(paid_reward_json)),
  `paid_mail_id` BIGINT,
  `paid_cost` BIGINT CHECK(paid_cost IS NULL OR paid_cost>=0),
  `paid_revision` BIGINT,
  `paid_day` BIGINT,
  PRIMARY KEY (`character_id`, `instance_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`),
  FOREIGN KEY (`character_id`, `instance_id`) REFERENCES `character_dungeon_card_rewards` (`character_id`, `instance_id`),
  FOREIGN KEY (`bonus_mail_id`) REFERENCES `mailbox_messages` (`mail_id`),
  FOREIGN KEY (`paid_mail_id`) REFERENCES `mailbox_messages` (`mail_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_dungeon_card_rewards` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `instance_id` VARCHAR(160) NOT NULL,
  `plan_json` LONGTEXT NOT NULL CHECK(json_valid(plan_json) AND LOWER(JSON_TYPE(plan_json))='object'),
  `reward_json` LONGTEXT NOT NULL CHECK(json_valid(reward_json) AND LOWER(JSON_TYPE(reward_json))='object'),
  `mail_id` BIGINT,
  `revision` BIGINT NOT NULL CHECK(revision>=0),
  `claimed` BIGINT NOT NULL DEFAULT 1 CHECK(claimed IN(0,1)),
  PRIMARY KEY (`character_id`, `instance_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`),
  FOREIGN KEY (`character_id`, `instance_id`) REFERENCES `character_dungeon_settlement_receipts` (`character_id`, `instance_id`),
  FOREIGN KEY (`mail_id`) REFERENCES `mailbox_messages` (`mail_id`),
  KEY `__fk_ref_0` (`character_id`, `instance_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `server_events` (
  `event_id` BIGINT NOT NULL PRIMARY KEY CHECK(event_id BETWEEN 1 AND 65535),
  `revision` BIGINT NOT NULL CHECK(revision>0),
  `starts_at` BIGINT,
  `ends_at` BIGINT,
  `override_active` BIGINT CHECK(override_active IS NULL OR override_active IN (0,1)),
  CHECK((starts_at IS NULL AND ends_at IS NULL) OR (starts_at IS NOT NULL AND ends_at IS NOT NULL AND starts_at>=0 AND ends_at>starts_at AND ends_at<=253402300799))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_tp_sources` (
  `character_id` BIGINT PRIMARY KEY,
  `bonus_tp` BIGINT NOT NULL CHECK(bonus_tp BETWEEN 0 AND 65535),
  FOREIGN KEY (`character_id`) REFERENCES `characters` (`id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_skill_commands` (
  `character_id` BIGINT NOT NULL,
  `context` BIGINT NOT NULL CHECK(context IN(0,1)),
  `skill_id` BIGINT NOT NULL CHECK(skill_id BETWEEN 0 AND 65535),
  `keys` LONGBLOB NOT NULL CHECK(1=1 AND OCTET_LENGTH(`keys`) BETWEEN 1 AND 255),
  PRIMARY KEY (`character_id`, `context`, `skill_id`),
  FOREIGN KEY (`character_id`) REFERENCES `characters` (`id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_skill_combos` (
  `character_id` BIGINT NOT NULL,
  `context` BIGINT NOT NULL CHECK(context IN(0,1)),
  `root_id` BIGINT NOT NULL CHECK(root_id BETWEEN 1 AND 32767),
  `children` LONGBLOB NOT NULL CHECK(1=1 AND OCTET_LENGTH(children)<=12 AND OCTET_LENGTH(children)%2=0),
  PRIMARY KEY (`character_id`, `context`, `root_id`),
  FOREIGN KEY (`character_id`) REFERENCES `characters` (`id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `auction_listings` (
  `listing_id` BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY,
  `seller_character_id` BIGINT,
  `seller_name` LONGTEXT NOT NULL,
  `item_template_id` BIGINT NOT NULL CHECK(item_template_id BETWEEN 0 AND 2147483647),
  `item_kind` BIGINT NOT NULL CHECK(item_kind BETWEEN 0 AND 255),
  `item_count` BIGINT NOT NULL CHECK(item_count BETWEEN 1 AND 2147483647),
  `item_entry` LONGBLOB NOT NULL CHECK(1=1 AND OCTET_LENGTH(item_entry)>0),
  `starting_price` BIGINT NOT NULL CHECK(starting_price BETWEEN 0 AND 2147483647),
  `buyout_price` BIGINT NOT NULL CHECK(buyout_price BETWEEN -1 AND 2147483647),
  `current_bid` BIGINT NOT NULL DEFAULT 0 CHECK(current_bid BETWEEN 0 AND 2147483647),
  `current_bidder_character_id` BIGINT,
  `state` BIGINT NOT NULL CHECK(state BETWEEN 0 AND 3),
  `posted_at_unix` BIGINT NOT NULL CHECK(posted_at_unix>=0),
  `expires_at_unix` BIGINT NOT NULL CHECK(expires_at_unix>=posted_at_unix),
  `settled_at_unix` BIGINT,
  `deposit_gold` BIGINT NOT NULL DEFAULT 0 CHECK(deposit_gold BETWEEN 0 AND 2147483647),
  `custody_source` BIGINT NOT NULL DEFAULT 0 CHECK(custody_source IN (0,1)),
  `price_currency` BIGINT NOT NULL DEFAULT 0 CHECK(price_currency=custody_source)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_title_book_slots` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `list_type` BIGINT NOT NULL CHECK(list_type BETWEEN 18 AND 22),
  `slot_index` BIGINT NOT NULL CHECK(slot_index BETWEEN 0 AND 255),
  `item_uid` BIGINT NOT NULL UNIQUE,
  PRIMARY KEY (`character_id`, `list_type`, `slot_index`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`),
  FOREIGN KEY (`account`, `character_id`, `item_uid`) REFERENCES `character_inventory_items` (`account`, `owner_character_id`, `item_uid`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_title_progress` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `quest_id` BIGINT NOT NULL CHECK(quest_id BETWEEN 1 AND 29999),
  `remaining1` BIGINT NOT NULL CHECK(remaining1 BETWEEN 0 AND 65535),
  `remaining2` BIGINT NOT NULL CHECK(remaining2 BETWEEN 0 AND 65535),
  `remaining3` BIGINT NOT NULL CHECK(remaining3 BETWEEN 0 AND 65535),
  `completed_revision` BIGINT NOT NULL DEFAULT 0 CHECK(completed_revision>=0),
  PRIMARY KEY (`character_id`, `quest_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`),
  CHECK((remaining1+remaining2+remaining3=0 AND completed_revision>0) OR (remaining1+remaining2+remaining3>0 AND completed_revision=0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_title_sections` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `section_key` BIGINT NOT NULL CHECK(section_key BETWEEN 0 AND 1279),
  `revision` BIGINT NOT NULL CHECK(revision>0),
  PRIMARY KEY (`character_id`, `section_key`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_collectbox_state` (
  `character_id` BIGINT PRIMARY KEY,
  `account` VARCHAR(160) NOT NULL,
  `selected_box` BIGINT NOT NULL CHECK(selected_box BETWEEN 0 AND 255),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_collectbox_slots` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `box_index` BIGINT NOT NULL CHECK(box_index BETWEEN 1 AND 255),
  `slot_index` BIGINT NOT NULL CHECK(slot_index BETWEEN 0 AND 65535),
  `item_id` BIGINT NOT NULL CHECK(item_id BETWEEN 1 AND 2147483647),
  PRIMARY KEY (`character_id`, `box_index`, `slot_index`),
  UNIQUE (`character_id`, `box_index`, `item_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_collectbox_expirations` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `box_index` BIGINT NOT NULL CHECK(box_index BETWEEN 1 AND 255),
  `expires_at` BIGINT NOT NULL CHECK(expires_at>0),
  PRIMARY KEY (`character_id`, `box_index`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_skill_switch_inventory` (
  `character_id` BIGINT PRIMARY KEY,
  `account` VARCHAR(160) NOT NULL,
  `skill_id` BIGINT NOT NULL CHECK(skill_id BETWEEN 0 AND 65534),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE,
  KEY `__fk_ref_0` (`character_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_skill_switch_inventory_items` (
  `character_id` BIGINT NOT NULL,
  `equipment_part` BIGINT NOT NULL CHECK(equipment_part BETWEEN 0 AND 35),
  `item_uid` BIGINT NOT NULL CHECK(item_uid>0),
  `item_id` BIGINT NOT NULL CHECK(item_id>0),
  PRIMARY KEY (`character_id`, `equipment_part`),
  UNIQUE (`character_id`, `item_uid`),
  FOREIGN KEY (`character_id`) REFERENCES `character_skill_switch_inventory` (`character_id`) ON DELETE CASCADE,
  FOREIGN KEY (`item_uid`) REFERENCES `character_inventory_items` (`item_uid`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_adventure_representatives` (
  `account` VARCHAR(160) NOT NULL,
  `job` BIGINT NOT NULL CHECK(job BETWEEN 0 AND 15),
  `grow` BIGINT NOT NULL CHECK(grow BETWEEN 1 AND 15),
  `character_id` BIGINT,
  PRIMARY KEY (`account`, `job`, `grow`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE,
  FOREIGN KEY (`account`) REFERENCES `account_adventures` (`account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_adventure_purchases` (
  `account` VARCHAR(160) NOT NULL,
  `item_id` BIGINT NOT NULL CHECK(item_id>0),
  `count` BIGINT NOT NULL CHECK(count BETWEEN 1 AND 4294967295),
  PRIMARY KEY (`account`, `item_id`),
  FOREIGN KEY (`account`) REFERENCES `account_adventures` (`account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_adventure_weekly_config` (
  `account` VARCHAR(160) PRIMARY KEY,
  `slots` LONGBLOB NOT NULL CHECK(1=1 AND OCTET_LENGTH(slots)=5),
  FOREIGN KEY (`account`) REFERENCES `account_adventures` (`account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_weekly_dungeon` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `week` BIGINT NOT NULL CHECK(week BETWEEN 0 AND 99999999),
  `slot` BIGINT NOT NULL CHECK(slot BETWEEN 0 AND 8),
  `used` BIGINT NOT NULL CHECK(used BETWEEN 0 AND 1000000),
  PRIMARY KEY (`character_id`, `week`, `slot`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_adventure_expeditions` (
  `account` VARCHAR(160) NOT NULL,
  `area` BIGINT NOT NULL CHECK(area BETWEEN 1 AND 255),
  `run_id` VARCHAR(160) NOT NULL UNIQUE CHECK(CHAR_LENGTH(run_id)=32),
  `started` BIGINT NOT NULL CHECK(started>=0),
  `ends` BIGINT NOT NULL CHECK(ends>started),
  `reward` BIGINT NOT NULL CHECK(reward BETWEEN 0 AND 4294967295),
  `extra_reward` BIGINT NOT NULL CHECK(extra_reward BETWEEN 0 AND 4294967295),
  `attributes` LONGTEXT NOT NULL CHECK(json_valid(attributes)),
  PRIMARY KEY (`account`, `area`),
  FOREIGN KEY (`account`) REFERENCES `account_adventures` (`account`),
  KEY `__fk_ref_0` (`account`, `area`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_adventure_expedition_members` (
  `account` VARCHAR(160) NOT NULL,
  `area` BIGINT NOT NULL,
  `ordinal` BIGINT NOT NULL CHECK(ordinal BETWEEN 0 AND 3),
  `character_id` BIGINT NOT NULL,
  `member_snapshot` LONGTEXT NOT NULL CHECK(json_valid(member_snapshot)),
  PRIMARY KEY (`account`, `area`, `ordinal`),
  UNIQUE (`account`, `character_id`),
  FOREIGN KEY (`account`, `area`) REFERENCES `account_adventure_expeditions` (`account`, `area`) ON DELETE CASCADE,
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_adventure_receipts` (
  `account` VARCHAR(160) NOT NULL,
  `event_id` VARCHAR(160) NOT NULL,
  `character_id` BIGINT,
  `action` LONGTEXT NOT NULL,
  `amount` BIGINT NOT NULL CHECK(amount>=0),
  `before_revision` BIGINT NOT NULL CHECK(before_revision>=0),
  `revision` BIGINT NOT NULL CHECK(revision>before_revision),
  PRIMARY KEY (`account`, `event_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`),
  FOREIGN KEY (`account`) REFERENCES `account_adventures` (`account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_adventure_credits` (
  `character_id` BIGINT PRIMARY KEY,
  `account` VARCHAR(160) NOT NULL,
  `baseline_experience` BIGINT NOT NULL CHECK(baseline_experience>=0),
  `position_experience` BIGINT NOT NULL CHECK(position_experience>=0),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `adventure_ledger_meta` (
  `key` VARCHAR(160) NOT NULL PRIMARY KEY,
  `value` LONGTEXT NOT NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_hotkey_settings` (
  `account` VARCHAR(160) NOT NULL,
  `profile` BIGINT NOT NULL CHECK(profile IN (0,1)),
  `hotkeys` LONGBLOB NOT NULL CHECK(1=1 AND OCTET_LENGTH(hotkeys) BETWEEN 1 AND 1399),
  PRIMARY KEY (`account`, `profile`),
  FOREIGN KEY (`account`) REFERENCES `accounts` (`account_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_quest_effect_receipts` (
  `character_id` BIGINT NOT NULL,
  `operation_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(operation_id)=32),
  `before_revision` BIGINT NOT NULL CHECK(before_revision>=0),
  `revision` BIGINT NOT NULL CHECK(revision=before_revision+1),
  `claimed_quests` LONGTEXT NOT NULL CHECK(json_valid(claimed_quests) AND LOWER(JSON_TYPE(claimed_quests))='array'),
  `changed_items` LONGTEXT NOT NULL CHECK(json_valid(changed_items) AND LOWER(JSON_TYPE(changed_items))='array'),
  PRIMARY KEY (`character_id`, `operation_id`),
  FOREIGN KEY (`character_id`) REFERENCES `characters` (`id`),
  KEY `__fk_ref_0` (`character_id`, `operation_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_quest_special_reward_claims` (
  `character_id` BIGINT NOT NULL,
  `quest_id` BIGINT NOT NULL CHECK(quest_id BETWEEN 1 AND 29999),
  `operation_id` VARCHAR(160) NOT NULL,
  PRIMARY KEY (`character_id`, `quest_id`),
  FOREIGN KEY (`character_id`, `operation_id`) REFERENCES `character_quest_effect_receipts` (`character_id`, `operation_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guilds` (
  `guild_id` BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY,
  `name` VARCHAR(160) NOT NULL UNIQUE CHECK(CHAR_LENGTH(name) BETWEEN 1 AND 14),
  `address` VARCHAR(160) NOT NULL UNIQUE CHECK(CHAR_LENGTH(address) BETWEEN 1 AND 24),
  `master_character_id` BIGINT NOT NULL CHECK(master_character_id>0),
  `tier` BIGINT NOT NULL DEFAULT 0 CHECK(tier BETWEEN 0 AND 4),
  `level` BIGINT NOT NULL DEFAULT 1 CHECK(level BETWEEN 1 AND 50),
  `experience` BIGINT NOT NULL DEFAULT 0 CHECK(experience>=0),
  `public_funds` BIGINT NOT NULL DEFAULT 0 CHECK(public_funds BETWEEN 0 AND 2147483647),
  `guild_crystal` BIGINT NOT NULL DEFAULT 0 CHECK(guild_crystal BETWEEN 0 AND 2147483647),
  `notice` LONGTEXT NOT NULL DEFAULT '',
  `memo` LONGTEXT NOT NULL DEFAULT '',
  `created_at_unix` BIGINT NOT NULL CHECK(created_at_unix>=0),
  KEY `__fk_ref_0` (`guild_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_members` (
  `guild_id` BIGINT NOT NULL,
  `character_id` BIGINT NOT NULL UNIQUE CHECK(character_id>0),
  `grade` BIGINT NOT NULL DEFAULT 0 CHECK(grade BETWEEN 0 AND 255),
  `contribution` BIGINT NOT NULL DEFAULT 0 CHECK(contribution BETWEEN 0 AND 2147483647),
  `member_memo` LONGTEXT NOT NULL DEFAULT '',
  `joined_at_unix` BIGINT NOT NULL CHECK(joined_at_unix>=0),
  `last_login_unix` BIGINT NOT NULL DEFAULT 0 CHECK(last_login_unix>=0),
  PRIMARY KEY (`guild_id`, `character_id`),
  FOREIGN KEY (`guild_id`) REFERENCES `guilds` (`guild_id`) ON DELETE CASCADE,
  FOREIGN KEY (`character_id`) REFERENCES `characters` (`id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_quest_stage_witnesses` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `source_acceptance_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(source_acceptance_id)=32 AND source_acceptance_id NOT REGEXP BINARY '[^0-9a-f]'),
  `source_quest_id` BIGINT NOT NULL CHECK(source_quest_id BETWEEN 1 AND 29999),
  `source_revision` BIGINT NOT NULL CHECK(source_revision>0),
  `target_level` BIGINT NOT NULL CHECK(target_level BETWEEN 1 AND 95),
  `rule_version` BIGINT NOT NULL CHECK(rule_version>0),
  `status` LONGTEXT NOT NULL CHECK(status IN('Deferred','Granted','Satisfied','Invalidated')),
  `proof` LONGTEXT NOT NULL CHECK(json_valid(proof) AND LOWER(JSON_TYPE(proof))='object'),
  PRIMARY KEY (`character_id`, `source_acceptance_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`),
  FOREIGN KEY (`character_id`, `source_acceptance_id`) REFERENCES `character_quest_completion_receipts` (`character_id`, `acceptance_id`),
  KEY `__fk_ref_0` (`character_id`, `source_acceptance_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_quest_stage_claims` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `source_acceptance_id` VARCHAR(160) NOT NULL,
  `trigger_acceptance_id` VARCHAR(160) NOT NULL,
  `target_level` BIGINT NOT NULL CHECK(target_level BETWEEN 1 AND 95),
  `before_experience` BIGINT NOT NULL CHECK(before_experience>=0),
  `after_experience` BIGINT NOT NULL CHECK(after_experience>=before_experience),
  `amount` BIGINT NOT NULL CHECK(amount BETWEEN 0 AND 2147483647 AND after_experience-before_experience=amount),
  `revision` BIGINT NOT NULL CHECK(revision>0),
  UNIQUE (`character_id`, `target_level`),
  UNIQUE (`character_id`, `source_acceptance_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`),
  FOREIGN KEY (`character_id`, `source_acceptance_id`) REFERENCES `character_quest_stage_witnesses` (`character_id`, `source_acceptance_id`),
  FOREIGN KEY (`character_id`, `trigger_acceptance_id`) REFERENCES `character_quest_completion_receipts` (`character_id`, `acceptance_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `backfill95_mail_receipts` (
  `delivery_key` VARCHAR(160) PRIMARY KEY,
  `mail_id` BIGINT NOT NULL UNIQUE,
  `source_sha256` LONGTEXT NOT NULL,
  `source_json` LONGTEXT NOT NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `backfill95_extra_receipts` (
  `source_key` VARCHAR(160) PRIMARY KEY,
  `source_sha256` LONGTEXT NOT NULL,
  `target` LONGTEXT NOT NULL,
  `disposition` LONGTEXT NOT NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `migration_101_full_backfill_receipts` (
  `batch` VARCHAR(160) primary key,
  `input_hashes` LONGTEXT not null,
  `evidence` LONGTEXT not null CHECK(json_valid(evidence))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_quick_swap` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `profile` BIGINT NOT NULL CHECK(profile BETWEEN 0 AND 5),
  `hotkey` BIGINT NOT NULL CHECK(hotkey BETWEEN 0 AND 459007),
  `items` LONGTEXT NOT NULL,
  PRIMARY KEY (`character_id`, `profile`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `activeness_daily` (
  `character_id` BIGINT PRIMARY KEY,
  `account` VARCHAR(160) NOT NULL,
  `day` BIGINT NOT NULL,
  `fingerprint` BIGINT NOT NULL CHECK(fingerprint>0),
  `progress` LONGBLOB NOT NULL CHECK(1=1 AND OCTET_LENGTH(progress)=16),
  `claimed` BIGINT NOT NULL CHECK(claimed BETWEEN 0 AND 7),
  `preserved` BIGINT NOT NULL CHECK((CAST(preserved AS UNSIGNED) & ~CAST(claimed AS UNSIGNED)) = 0 AND preserved BETWEEN 0 AND 7),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE,
  KEY `__fk_ref_0` (`character_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `activeness_events` (
  `character_id` BIGINT NOT NULL,
  `task` BIGINT NOT NULL CHECK(task BETWEEN 1 AND 8),
  `event_key` VARCHAR(160) NOT NULL,
  PRIMARY KEY (`character_id`, `task`, `event_key`),
  FOREIGN KEY (`character_id`) REFERENCES `activeness_daily` (`character_id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `xiaoyue_activity_events` (
  `account` VARCHAR(160) NOT NULL,
  `character_id` BIGINT NOT NULL CHECK(character_id>0),
  `event_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(event_id) BETWEEN 1 AND 128),
  `metric` VARCHAR(160) NOT NULL CHECK(metric IN ('fatigue_spent','abyss_completed','epic_pickup','unique_pickup', 'legendary_pickup','adventure_recommended_dungeon_clears','colorless_spent','gold_reinforce_spent', 'gold_amplify_spent','gold_forge_spent','gold_repair_spent','gold_enchant_spent')),
  `amount` BIGINT NOT NULL CHECK(amount>0),
  `dungeon_id` BIGINT NOT NULL CHECK(dungeon_id>=0),
  `service_day` VARCHAR(160) NOT NULL,
  `occurred_at` BIGINT NOT NULL,
  PRIMARY KEY (`account`, `character_id`, `event_id`, `metric`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `invite_signups` (
  `account` VARCHAR(160) PRIMARY KEY,
  `registered_at` BIGINT NOT NULL CHECK(registered_at>=0),
  FOREIGN KEY (`account`) REFERENCES `accounts` (`account_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `invite_accounts` (
  `account` VARCHAR(160) PRIMARY KEY,
  `code` VARCHAR(160) NOT NULL UNIQUE,
  `inviter` VARCHAR(160),
  `bound_at` BIGINT,
  `clear_at` BIGINT,
  `settlement_id` LONGTEXT,
  `clear_character` BIGINT,
  `clear_dungeon` BIGINT,
  `claimed_at` BIGINT,
  `claimed_character` BIGINT,
  `claimed_role` LONGTEXT,
  CHECK(inviter IS NULL OR inviter<>account),
  CHECK((inviter IS NULL)=(bound_at IS NULL)),
  CHECK((clear_at IS NULL)=(settlement_id IS NULL) AND (clear_at IS NULL)=(clear_character IS NULL)),
  CHECK((claimed_at IS NULL)=(claimed_character IS NULL) AND (claimed_at IS NULL)=(claimed_role IS NULL)),
  CHECK(claimed_role IN ('invitee','inviter')),
  FOREIGN KEY (`account`) REFERENCES `accounts` (`account_id`),
  FOREIGN KEY (`inviter`) REFERENCES `invite_accounts` (`account`),
  KEY `__fk_ref_0` (`account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `woodpecker_clears` (
  `character_id` BIGINT NOT NULL,
  `hash` VARCHAR(160) NOT NULL,
  `account` LONGTEXT NOT NULL,
  `name` LONGTEXT NOT NULL,
  `job` BIGINT NOT NULL,
  `grow_type` BIGINT NOT NULL,
  `level` BIGINT NOT NULL,
  `dungeon_id` BIGINT NOT NULL,
  `dungeon_name` LONGTEXT NOT NULL,
  `difficulty` BIGINT NOT NULL,
  `started` BIGINT NOT NULL,
  `finished` BIGINT NOT NULL CHECK(finished>=started),
  `fatigue` BIGINT,
  PRIMARY KEY (`character_id`, `hash`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `woodpecker_queries` (
  `character_id` BIGINT NOT NULL,
  `queried` BIGINT NOT NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `woodpecker_reports` (
  `id` BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY,
  `reporter` BIGINT NOT NULL,
  `suspect` BIGINT NOT NULL,
  `hash` VARCHAR(160) NOT NULL,
  `snapshot` LONGTEXT NOT NULL CHECK(json_valid(snapshot)),
  `created` BIGINT NOT NULL,
  `status` VARCHAR(160) NOT NULL CHECK(status IN ('pending','confirmed','rewarded','dismissed')),
  `review_note` LONGTEXT NOT NULL DEFAULT '',
  `reviewed_by` LONGTEXT NOT NULL DEFAULT '',
  `reviewed` BIGINT,
  KEY `__fk_ref_0` (`id`),
  `__u_wp_pending_0` BIGINT GENERATED ALWAYS AS (IF(status='pending', `reporter`, NULL)) VIRTUAL,
  `__u_wp_pending_1` BIGINT GENERATED ALWAYS AS (IF(status='pending', `suspect`, NULL)) VIRTUAL,
  `__u_wp_pending_2` VARCHAR(160) GENERATED ALWAYS AS (IF(status='pending', `hash`, NULL)) VIRTUAL,
  UNIQUE KEY `wp_pending` (`__u_wp_pending_0`, `__u_wp_pending_1`, `__u_wp_pending_2`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `woodpecker_reviews` (
  `id` BIGINT PRIMARY KEY,
  `report_id` BIGINT NOT NULL,
  `reviewed` BIGINT NOT NULL,
  `reviewer` LONGTEXT NOT NULL,
  `status` LONGTEXT NOT NULL,
  `note` LONGTEXT NOT NULL,
  FOREIGN KEY (`report_id`) REFERENCES `woodpecker_reports` (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_friend_pairs` (
  `sender` VARCHAR(160) NOT NULL,
  `recipient` VARCHAR(160) NOT NULL,
  `accepted` BIGINT NOT NULL DEFAULT 0 CHECK(accepted IN (0,1)),
  `stamp` BIGINT NOT NULL CHECK(stamp BETWEEN 0 AND 4294967295),
  `message` LONGTEXT NOT NULL,
  `sender_name` LONGTEXT NOT NULL,
  `recipient_name` LONGTEXT NOT NULL,
  `sender_character` BIGINT NOT NULL,
  `recipient_character` BIGINT NOT NULL,
  `sender_character_name` LONGTEXT NOT NULL,
  `recipient_character_name` LONGTEXT NOT NULL,
  `sender_note` LONGTEXT NOT NULL,
  `recipient_note` LONGTEXT NOT NULL DEFAULT '',
  `sender_group` BIGINT NOT NULL CHECK(sender_group BETWEEN 0 AND 4),
  `recipient_group` BIGINT NOT NULL DEFAULT 0 CHECK(recipient_group BETWEEN 0 AND 4),
  PRIMARY KEY (`sender`, `recipient`),
  CHECK(sender<>recipient),
  FOREIGN KEY (`sender`) REFERENCES `accounts` (`account_id`) ON DELETE CASCADE,
  FOREIGN KEY (`recipient`) REFERENCES `accounts` (`account_id`) ON DELETE CASCADE,
  `__e_account_friend_pair_identity_0` VARCHAR(191) GENERATED ALWAYS AS (LEAST(sender,recipient)) VIRTUAL,
  `__e_account_friend_pair_identity_1` VARCHAR(191) GENERATED ALWAYS AS (GREATEST(sender,recipient)) VIRTUAL,
  UNIQUE KEY `account_friend_pair_identity` (`__e_account_friend_pair_identity_0`, `__e_account_friend_pair_identity_1`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_friend_groups` (
  `owner` VARCHAR(160) NOT NULL,
  `slot` BIGINT NOT NULL CHECK(slot BETWEEN 0 AND 3),
  `icon` BIGINT NOT NULL CHECK(icon BETWEEN 0 AND 7),
  `name` LONGTEXT NOT NULL,
  PRIMARY KEY (`owner`, `slot`),
  FOREIGN KEY (`owner`) REFERENCES `accounts` (`account_id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_friend_daily` (
  `owner` VARCHAR(160) NOT NULL,
  `day` BIGINT NOT NULL,
  `used` BIGINT NOT NULL CHECK(used BETWEEN 1 AND 50),
  PRIMARY KEY (`owner`, `day`),
  FOREIGN KEY (`owner`) REFERENCES `accounts` (`account_id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_united_friends` (
  `owner_id` BIGINT NOT NULL,
  `peer_id` BIGINT NOT NULL,
  `server_index` BIGINT NOT NULL CHECK(server_index BETWEEN 0 AND 249),
  PRIMARY KEY (`owner_id`, `peer_id`),
  CHECK(owner_id<>peer_id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_battle_pass` (
  `account` VARCHAR(160) PRIMARY KEY,
  `revision` BIGINT NOT NULL CHECK(revision>0),
  `certificate` BIGINT NOT NULL CHECK(certificate IN(0,1)),
  `deluxe` BIGINT NOT NULL CHECK(deluxe IN(0,1)),
  `experience` BIGINT NOT NULL CHECK(experience BETWEEN 0 AND 2147483647),
  `claims` LONGBLOB NOT NULL CHECK(OCTET_LENGTH(claims)=20),
  `visit_day` BIGINT NOT NULL CHECK(visit_day>=-1),
  `visit_claim_day` BIGINT NOT NULL CHECK(visit_claim_day BETWEEN -1 AND visit_day),
  FOREIGN KEY (`account`) REFERENCES `accounts` (`account_id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_dungeon_permissions` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `dungeon_id` BIGINT NOT NULL CHECK(dungeon_id>0),
  `max_difficulty` BIGINT NOT NULL CHECK(max_difficulty BETWEEN 0 AND 4),
  PRIMARY KEY (`character_id`, `dungeon_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_dungeon_permissions` (
  `account` VARCHAR(160) NOT NULL,
  `dungeon_id` BIGINT NOT NULL CHECK(dungeon_id>0),
  `max_difficulty` BIGINT NOT NULL CHECK(max_difficulty BETWEEN 0 AND 4),
  PRIMARY KEY (`account`, `dungeon_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_tower_of_dazzlement` (
  `character_id` BIGINT PRIMARY KEY,
  `account` VARCHAR(160) NOT NULL,
  `week_key` BIGINT NOT NULL,
  `cleared_floor` BIGINT NOT NULL DEFAULT 0 CHECK(cleared_floor BETWEEN 0 AND 7),
  `last_clear_day` BIGINT NOT NULL DEFAULT 0,
  `last_dungeon_id` BIGINT NOT NULL DEFAULT 0,
  `storage_json` LONGTEXT NOT NULL DEFAULT '[]' CHECK(json_valid(storage_json) AND LOWER(JSON_TYPE(storage_json))='array'),
  `selected_json` LONGTEXT NOT NULL DEFAULT '[]' CHECK(json_valid(selected_json) AND LOWER(JSON_TYPE(selected_json))='array'),
  `reward_selectable` BIGINT NOT NULL DEFAULT 0 CHECK(reward_selectable IN(0,1)),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_quick_chat` (
  `account` VARCHAR(160) NOT NULL,
  `bank` BIGINT NOT NULL CHECK(bank IN (0,1)),
  `quick_chat` LONGBLOB NOT NULL CHECK(1=1 AND OCTET_LENGTH(quick_chat)=300),
  PRIMARY KEY (`account`, `bank`),
  FOREIGN KEY (`account`) REFERENCES `accounts` (`account_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_grief_tower` (
  `account` VARCHAR(160) PRIMARY KEY,
  `game_day` BIGINT NOT NULL CHECK(game_day>0),
  `used` BIGINT NOT NULL CHECK(used>=0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_grief_tower` (
  `character_id` BIGINT PRIMARY KEY,
  `account` VARCHAR(160) NOT NULL,
  `game_day` BIGINT NOT NULL CHECK(game_day>0),
  `cleared` BIGINT NOT NULL CHECK(cleared IN(0,1)),
  `layer` BIGINT NOT NULL CHECK(layer BETWEEN 1 AND 101),
  `instance_id` LONGTEXT NOT NULL CHECK(CHAR_LENGTH(instance_id)=32),
  `task_attempt` BIGINT NOT NULL CHECK(task_attempt>0),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_grief_tower_entries` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `instance_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(instance_id)=32),
  `task_attempt` BIGINT NOT NULL CHECK(task_attempt>0),
  `game_day` BIGINT NOT NULL CHECK(game_day>0),
  `layer` BIGINT NOT NULL CHECK(layer BETWEEN 1 AND 100),
  `dungeon_id` BIGINT NOT NULL CHECK(dungeon_id>0),
  `invitation` BIGINT NOT NULL CHECK(invitation IN(0,1)),
  `account_used` BIGINT NOT NULL CHECK(account_used>=0),
  `account_limit` BIGINT NOT NULL CHECK(account_limit>0),
  `revision` BIGINT NOT NULL CHECK(revision>0),
  PRIMARY KEY (`character_id`, `instance_id`),
  UNIQUE (`character_id`, `task_attempt`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE,
  KEY `__fk_ref_0` (`character_id`, `instance_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_grief_tower_clears` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `instance_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(instance_id)=32),
  `event_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(event_id)=32),
  `task_attempt` BIGINT NOT NULL CHECK(task_attempt>0),
  `game_day` BIGINT NOT NULL CHECK(game_day>0),
  `layer` BIGINT NOT NULL CHECK(layer BETWEEN 1 AND 100),
  `dungeon_id` BIGINT NOT NULL CHECK(dungeon_id>0),
  `reward_json` LONGTEXT NOT NULL CHECK(json_valid(reward_json)),
  `mail_id` BIGINT,
  `revision` BIGINT NOT NULL CHECK(revision>0),
  PRIMARY KEY (`character_id`, `instance_id`),
  UNIQUE (`character_id`, `event_id`),
  FOREIGN KEY (`character_id`, `instance_id`) REFERENCES `character_grief_tower_entries` (`character_id`, `instance_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`),
  FOREIGN KEY (`mail_id`) REFERENCES `mailbox_messages` (`mail_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `dungeon_special_entry_receipts` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `instance_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(instance_id)=32 AND instance_id NOT REGEXP BINARY '[^0-9a-f]'),
  `task_attempt` BIGINT NOT NULL CHECK(task_attempt>0),
  `service_day` BIGINT NOT NULL CHECK(service_day BETWEEN 1 AND 3652058),
  `kind` BIGINT NOT NULL CHECK(kind BETWEEN 1 AND 3),
  `dungeon_id` BIGINT NOT NULL CHECK(dungeon_id>0),
  `layer` BIGINT NOT NULL CHECK((kind=3 AND layer BETWEEN 1 AND 100) OR (kind<>3 AND layer=0)),
  `gold` BIGINT NOT NULL CHECK(gold BETWEEN 0 AND 2147483647),
  `revision` BIGINT NOT NULL CHECK(revision>0),
  PRIMARY KEY (`character_id`, `instance_id`),
  UNIQUE (`character_id`, `task_attempt`),
  KEY `__fk_ref_0` (`character_id`, `instance_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `dungeon_altar_clear_receipts` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `instance_id` VARCHAR(160) NOT NULL,
  `event_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(event_id)=32 AND event_id NOT REGEXP BINARY '[^0-9a-f]'),
  `task_attempt` BIGINT NOT NULL CHECK(task_attempt>0),
  `epoch` BIGINT NOT NULL CHECK(epoch>0),
  `dungeon_id` BIGINT NOT NULL CHECK(dungeon_id IN (11006,11007)),
  `completed_rounds` BIGINT NOT NULL CHECK(completed_rounds BETWEEN 0 AND maximum_rounds),
  `maximum_rounds` BIGINT NOT NULL CHECK((dungeon_id=11006 AND maximum_rounds=15) OR (dungeon_id=11007 AND maximum_rounds=7)),
  `play_milliseconds` BIGINT NOT NULL CHECK(play_milliseconds BETWEEN 0 AND 4294967295),
  `cleared` BIGINT NOT NULL CHECK(cleared IN (0,1) AND (cleared=0 OR completed_rounds=maximum_rounds)),
  `death_events` LONGTEXT NOT NULL,
  `reward_json` LONGTEXT NOT NULL,
  `gained_experience` BIGINT NOT NULL CHECK(gained_experience BETWEEN 0 AND 1000000),
  `proficiency_gained` BIGINT NOT NULL CHECK(proficiency_gained BETWEEN 0 AND 1000000),
  PRIMARY KEY (`character_id`, `instance_id`),
  UNIQUE (`character_id`, `event_id`),
  FOREIGN KEY (`character_id`, `instance_id`) REFERENCES `dungeon_special_entry_receipts` (`character_id`, `instance_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `dungeon_despair_progress` (
  `character_id` BIGINT NOT NULL PRIMARY KEY,
  `account` LONGTEXT NOT NULL,
  `next_layer` BIGINT NOT NULL CHECK(next_layer BETWEEN 1 AND 100),
  `last_clear_day` BIGINT NOT NULL CHECK(last_clear_day BETWEEN 0 AND 3652058),
  `clear_count` BIGINT NOT NULL CHECK(clear_count>=0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `dungeon_despair_clear_receipts` (
  `character_id` BIGINT NOT NULL,
  `account` LONGTEXT NOT NULL,
  `instance_id` VARCHAR(160) NOT NULL,
  `event_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(event_id)=32 AND event_id NOT REGEXP BINARY '[^0-9a-f]'),
  `task_attempt` BIGINT NOT NULL CHECK(task_attempt>0),
  `epoch` BIGINT NOT NULL CHECK(epoch>0),
  `dungeon_id` BIGINT NOT NULL CHECK(dungeon_id BETWEEN 11008 AND 11107),
  `clear_day` BIGINT NOT NULL CHECK(clear_day BETWEEN 1 AND 3652058),
  `play_milliseconds` BIGINT NOT NULL CHECK(play_milliseconds BETWEEN 0 AND 4294967295),
  `death_events` LONGTEXT NOT NULL,
  `assets_json` LONGTEXT NOT NULL,
  PRIMARY KEY (`character_id`, `instance_id`),
  UNIQUE (`character_id`, `event_id`),
  FOREIGN KEY (`character_id`, `instance_id`) REFERENCES `dungeon_special_entry_receipts` (`character_id`, `instance_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_dungeon_loot_receipts` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `event_id` VARCHAR(160) NOT NULL,
  `instance_id` VARCHAR(160) NOT NULL,
  `task_attempt` BIGINT NOT NULL CHECK(task_attempt>0),
  `epoch` BIGINT NOT NULL CHECK(epoch>0),
  `map_id` BIGINT NOT NULL,
  `monster_key` BIGINT NOT NULL CHECK(monster_key BETWEEN 1 AND 65535),
  `rule_id` LONGTEXT NOT NULL,
  `resource_source` LONGTEXT NOT NULL,
  `ground_key` BIGINT CHECK(ground_key BETWEEN 1 AND 65535),
  `core` LONGTEXT CHECK(core IS NULL OR (json_valid(core) AND LOWER(JSON_TYPE(core))='object')),
  `x` BIGINT CHECK(x BETWEEN 0 AND 65535),
  `y` BIGINT CHECK(y BETWEEN 0 AND 65535),
  `record_slot` BIGINT CHECK(record_slot BETWEEN -32768 AND 32767),
  CHECK((ground_key IS NULL AND core IS NULL AND x IS NULL AND y IS NULL AND record_slot IS NULL) OR (ground_key IS NOT NULL AND core IS NOT NULL AND x IS NOT NULL AND y IS NOT NULL AND record_slot IS NOT NULL)),
  PRIMARY KEY (`character_id`, `event_id`),
  UNIQUE (`character_id`, `instance_id`, `ground_key`),
  FOREIGN KEY (`character_id`, `event_id`) REFERENCES `character_dungeon_growth_receipts` (`character_id`, `event_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`),
  KEY `__fk_ref_0` (`character_id`, `event_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_dungeon_pickup_receipts` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `event_id` VARCHAR(160) NOT NULL,
  `ground_key` BIGINT NOT NULL CHECK(ground_key BETWEEN 1 AND 65535),
  `instance_id` VARCHAR(160) NOT NULL,
  `task_attempt` BIGINT NOT NULL CHECK(task_attempt>0),
  `epoch` BIGINT NOT NULL CHECK(epoch>0),
  `destination_list` BIGINT NOT NULL,
  `destination_slot` BIGINT NOT NULL CHECK(destination_slot BETWEEN 0 AND 351),
  `item_uid` BIGINT NOT NULL CHECK(item_uid>0),
  `after_core` LONGTEXT NOT NULL CHECK(json_valid(after_core) AND LOWER(JSON_TYPE(after_core))='object'),
  `revision` BIGINT NOT NULL CHECK(revision>0),
  PRIMARY KEY (`character_id`, `event_id`),
  UNIQUE (`character_id`, `instance_id`, `ground_key`),
  FOREIGN KEY (`character_id`, `event_id`) REFERENCES `character_dungeon_loot_receipts` (`character_id`, `event_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_dungeon_drop_batches` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `event_id` VARCHAR(160) NOT NULL,
  `instance_id` VARCHAR(160) NOT NULL,
  `quest_id` BIGINT NOT NULL CHECK(quest_id>=0),
  `task_attempt` BIGINT NOT NULL CHECK(task_attempt>0),
  `epoch` BIGINT NOT NULL CHECK(epoch>0),
  `map_id` BIGINT NOT NULL,
  `monster_key` BIGINT NOT NULL CHECK(monster_key BETWEEN 1 AND 65535),
  `rule_id` LONGTEXT NOT NULL,
  `resource_source` LONGTEXT NOT NULL,
  `object_count` BIGINT NOT NULL CHECK(object_count BETWEEN 0 AND 500),
  `freeze_format` BIGINT NOT NULL DEFAULT 0 CHECK(freeze_format IN(0,1)),
  `combat_sequence` BIGINT CHECK(combat_sequence IS NULL OR combat_sequence>0),
  `committed_epoch` BIGINT CHECK(committed_epoch IS NULL OR committed_epoch>0),
  `map_snapshot` LONGTEXT CHECK(map_snapshot IS NULL OR (json_valid(map_snapshot) AND LOWER(JSON_TYPE(map_snapshot))='object')),
  `uses_collection` BIGINT CHECK(uses_collection IS NULL OR uses_collection IN(0,1)),
  PRIMARY KEY (`character_id`, `event_id`),
  UNIQUE (`character_id`, `event_id`, `instance_id`),
  UNIQUE (`character_id`, `instance_id`, `monster_key`),
  FOREIGN KEY (`character_id`, `event_id`) REFERENCES `character_dungeon_growth_receipts` (`character_id`, `event_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`),
  KEY `__fk_ref_0` (`character_id`, `event_id`, `instance_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_dungeon_drop_objects` (
  `character_id` BIGINT NOT NULL,
  `event_id` VARCHAR(160) NOT NULL,
  `instance_id` VARCHAR(160) NOT NULL,
  `ordinal` BIGINT NOT NULL CHECK(ordinal BETWEEN 0 AND 499),
  `ground_key` BIGINT NOT NULL CHECK(ground_key BETWEEN 1 AND 65535),
  `core` LONGTEXT CHECK(core IS NULL OR (json_valid(core) AND LOWER(JSON_TYPE(core))='object')),
  `gold_amount` BIGINT NOT NULL CHECK(gold_amount BETWEEN 0 AND 2147483647),
  `x` BIGINT NOT NULL CHECK(x BETWEEN 0 AND 65535),
  `y` BIGINT NOT NULL CHECK(y BETWEEN 0 AND 65535),
  `record_slot` BIGINT NOT NULL CHECK(record_slot BETWEEN -32768 AND 32767),
  CHECK((core IS NULL AND gold_amount>0) OR (core IS NOT NULL AND gold_amount=0)),
  PRIMARY KEY (`character_id`, `instance_id`, `ground_key`),
  UNIQUE (`character_id`, `event_id`, `ordinal`),
  UNIQUE (`character_id`, `event_id`, `instance_id`, `ground_key`),
  FOREIGN KEY (`character_id`, `event_id`, `instance_id`) REFERENCES `character_dungeon_drop_batches` (`character_id`, `event_id`, `instance_id`),
  KEY `__fk_ref_0` (`character_id`, `event_id`, `instance_id`, `ground_key`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_dungeon_drop_pickups` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `event_id` VARCHAR(160) NOT NULL,
  `ground_key` BIGINT NOT NULL,
  `instance_id` VARCHAR(160) NOT NULL,
  `task_attempt` BIGINT NOT NULL CHECK(task_attempt>0),
  `epoch` BIGINT NOT NULL CHECK(epoch>0),
  `destination_slot` BIGINT,
  `item_uid` BIGINT,
  `after_core` LONGTEXT,
  `currency_kind` BIGINT,
  `amount` BIGINT NOT NULL CHECK(amount>0),
  `after_balance` BIGINT,
  `account_revision` BIGINT,
  `revision` BIGINT NOT NULL CHECK(revision>0),
  `receipt_format` BIGINT NOT NULL DEFAULT 0 CHECK(receipt_format IN(0,1)),
  `destination_list` BIGINT CHECK(destination_list IS NULL OR destination_list BETWEEN 0 AND 255),
  `epic_piece` LONGTEXT CHECK(epic_piece IS NULL OR (json_valid(epic_piece) AND LOWER(JSON_TYPE(epic_piece))='object')),
  `account_material` LONGTEXT CHECK(account_material IS NULL OR (json_valid(account_material) AND LOWER(JSON_TYPE(account_material))='object')),
  CHECK((account_material IS NULL AND ((epic_piece IS NULL AND ((destination_slot IS NOT NULL AND item_uid IS NOT NULL AND destination_slot BETWEEN 0 AND 351 AND item_uid>0 AND after_core IS NOT NULL AND json_valid(after_core) AND LOWER(JSON_TYPE(after_core))='object' AND currency_kind IS NULL AND after_balance IS NULL AND account_revision IS NULL) OR (destination_slot IS NULL AND item_uid IS NULL AND after_core IS NULL AND currency_kind IS NOT NULL AND currency_kind BETWEEN 0 AND 18 AND after_balance IS NOT NULL AND after_balance>=0 AND account_revision IS NOT NULL AND account_revision>=0))) OR (epic_piece IS NOT NULL AND destination_slot IS NULL AND item_uid IS NULL AND after_core IS NULL AND currency_kind IS NULL AND after_balance IS NULL AND account_revision IS NULL AND LOWER(JSON_TYPE(JSON_EXTRACT(epic_piece,'$.Index'))) <=> 'integer' AND JSON_VALUE(epic_piece,'$.Index')>=0 AND LOWER(JSON_TYPE(JSON_EXTRACT(epic_piece,'$.PieceId'))) <=> 'integer' AND JSON_VALUE(epic_piece,'$.PieceId')>0 AND LOWER(JSON_TYPE(JSON_EXTRACT(epic_piece,'$.Amount'))) <=> 'integer' AND JSON_VALUE(epic_piece,'$.Amount')=amount AND LOWER(JSON_TYPE(JSON_EXTRACT(epic_piece,'$.Balance'))) <=> 'integer' AND JSON_VALUE(epic_piece,'$.Balance')>=amount AND LOWER(JSON_TYPE(JSON_EXTRACT(epic_piece,'$.BookRevision'))) <=> 'integer' AND JSON_VALUE(epic_piece,'$.BookRevision')>0))) OR (account_material IS NOT NULL AND epic_piece IS NULL AND destination_slot IS NULL AND item_uid IS NULL AND after_core IS NULL AND currency_kind IS NULL AND after_balance IS NULL AND account_revision IS NULL AND destination_list IS NULL AND receipt_format=1 AND LOWER(JSON_TYPE(JSON_EXTRACT(account_material,'$.ItemId'))) <=> 'integer' AND JSON_VALUE(account_material,'$.ItemId')>0 AND LOWER(JSON_TYPE(JSON_EXTRACT(account_material,'$.Amount'))) <=> 'integer' AND JSON_VALUE(account_material,'$.Amount')=amount AND LOWER(JSON_TYPE(JSON_EXTRACT(account_material,'$.Balance'))) <=> 'integer' AND JSON_VALUE(account_material,'$.Balance') BETWEEN amount AND 2147483647 AND LOWER(JSON_TYPE(JSON_EXTRACT(account_material,'$.WalletRevision'))) <=> 'integer' AND JSON_VALUE(account_material,'$.WalletRevision')>0)),
  PRIMARY KEY (`character_id`, `instance_id`, `ground_key`),
  FOREIGN KEY (`character_id`, `event_id`, `instance_id`, `ground_key`) REFERENCES `character_dungeon_drop_objects` (`character_id`, `event_id`, `instance_id`, `ground_key`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_dungeon_passive_pickups` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `ground_key` BIGINT NOT NULL CHECK(ground_key BETWEEN 1 AND 65535),
  `instance_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(instance_id)=32),
  `task_attempt` BIGINT NOT NULL CHECK(task_attempt>0),
  `epoch` BIGINT NOT NULL CHECK(epoch>0),
  `picked_core` LONGTEXT,
  `gold_amount` BIGINT NOT NULL CHECK(gold_amount>=0),
  `destination_slot` BIGINT,
  `item_uid` BIGINT,
  `after_core` LONGTEXT,
  `currency_kind` BIGINT,
  `amount` BIGINT NOT NULL CHECK(amount>0),
  `after_balance` BIGINT,
  `account_revision` BIGINT,
  `revision` BIGINT NOT NULL CHECK(revision>0),
  CHECK((picked_core IS NULL AND gold_amount>0) OR (picked_core IS NOT NULL AND json_valid(picked_core) AND LOWER(JSON_TYPE(picked_core))='object' AND gold_amount=0)),
  CHECK((destination_slot IS NOT NULL AND item_uid IS NOT NULL AND destination_slot BETWEEN 0 AND 351 AND item_uid>0 AND after_core IS NOT NULL AND json_valid(after_core) AND LOWER(JSON_TYPE(after_core))='object' AND currency_kind IS NULL AND after_balance IS NULL AND account_revision IS NULL) OR (destination_slot IS NULL AND item_uid IS NULL AND after_core IS NULL AND currency_kind IS NOT NULL AND currency_kind BETWEEN 0 AND 18 AND after_balance IS NOT NULL AND after_balance>=0 AND account_revision IS NOT NULL AND account_revision>=0)),
  PRIMARY KEY (`character_id`, `instance_id`, `ground_key`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_dungeon_incount` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `dungeon` BIGINT NOT NULL,
  `day` BIGINT NOT NULL,
  `daily_used` BIGINT NOT NULL CHECK(daily_used BETWEEN 0 AND 1000000),
  `week` BIGINT NOT NULL,
  `weekly_used` BIGINT NOT NULL CHECK(weekly_used BETWEEN 0 AND 1000000),
  PRIMARY KEY (`character_id`, `dungeon`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_dungeon_incount` (
  `account` VARCHAR(160) NOT NULL,
  `dungeon` BIGINT NOT NULL,
  `period` BIGINT NOT NULL,
  `used` BIGINT NOT NULL CHECK(used BETWEEN 0 AND 1000000),
  PRIMARY KEY (`account`, `dungeon`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_social_links` (
  `owner_id` BIGINT NOT NULL,
  `target_id` BIGINT NOT NULL,
  `kind` BIGINT NOT NULL CHECK(kind IN(0,1)),
  `created` BIGINT NOT NULL CHECK(created>=0),
  `memo` LONGTEXT NOT NULL DEFAULT '',
  PRIMARY KEY (`owner_id`, `target_id`, `kind`),
  CHECK(owner_id<>target_id),
  FOREIGN KEY (`owner_id`) REFERENCES `characters` (`id`) ON DELETE CASCADE,
  FOREIGN KEY (`target_id`) REFERENCES `characters` (`id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_social_links` (
  `owner_account` VARCHAR(160) NOT NULL,
  `target_account` VARCHAR(160) NOT NULL,
  `created` BIGINT NOT NULL CHECK(created>=0),
  `memo` LONGTEXT NOT NULL DEFAULT '',
  `group_id` BIGINT NOT NULL DEFAULT 0 CHECK(group_id BETWEEN 0 AND 255),
  PRIMARY KEY (`owner_account`, `target_account`),
  CHECK(owner_account<>target_account),
  FOREIGN KEY (`owner_account`) REFERENCES `accounts` (`account_id`),
  FOREIGN KEY (`target_account`) REFERENCES `accounts` (`account_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_social_requests` (
  `source_account` VARCHAR(160) NOT NULL,
  `target_account` VARCHAR(160) NOT NULL,
  `message` LONGTEXT NOT NULL,
  `created` BIGINT NOT NULL CHECK(created>=0),
  `memo` LONGTEXT NOT NULL DEFAULT '',
  `group_id` BIGINT NOT NULL DEFAULT 0 CHECK(group_id BETWEEN 0 AND 4),
  PRIMARY KEY (`source_account`, `target_account`),
  CHECK(source_account<>target_account),
  FOREIGN KEY (`source_account`) REFERENCES `accounts` (`account_id`),
  FOREIGN KEY (`target_account`) REFERENCES `accounts` (`account_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_epic_production` (
  `character_id` BIGINT PRIMARY KEY,
  `weapon_id` BIGINT NOT NULL CHECK(weapon_id>=0),
  `charge` BIGINT NOT NULL CHECK(charge>=0 AND (weapon_id<>0 OR charge=0)),
  `service_week` BIGINT NOT NULL CHECK(service_week>=-1),
  `weekly_uses` BIGINT NOT NULL CHECK(weekly_uses BETWEEN 0 AND 255),
  `since_big_chance` BIGINT NOT NULL CHECK(since_big_chance>=0),
  `special_uses` BIGINT NOT NULL CHECK(special_uses>=0),
  `additional_weekly_uses` BIGINT NOT NULL CHECK(additional_weekly_uses>=0),
  `intermediate_material_remainder` BIGINT NOT NULL CHECK(intermediate_material_remainder>=0),
  `ordinary_material_remainder` BIGINT NOT NULL CHECK(ordinary_material_remainder>=0),
  FOREIGN KEY (`character_id`) REFERENCES `characters` (`id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `quest_eligibility_mail_dispatches` (
  `account` VARCHAR(160) NOT NULL,
  `scope_character_id` BIGINT NOT NULL CHECK(scope_character_id>=0),
  `quest_id` BIGINT NOT NULL CHECK(quest_id>0),
  `recipient_id` BIGINT NOT NULL CHECK(recipient_id>0),
  `mail_id` BIGINT NOT NULL CHECK(mail_id>0),
  `resource_path` LONGTEXT NOT NULL,
  `dispatched_at` BIGINT NOT NULL CHECK(dispatched_at>=0),
  PRIMARY KEY (`account`, `scope_character_id`, `quest_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_pvp_training_skills` (
  `character_id` BIGINT PRIMARY KEY,
  `state_json` LONGTEXT NOT NULL CHECK(json_valid(state_json) AND LOWER(JSON_TYPE(state_json))='object'),
  `operation_id` LONGTEXT NOT NULL CHECK(CHAR_LENGTH(operation_id)=32),
  `before_revision` BIGINT NOT NULL CHECK(before_revision>=0),
  FOREIGN KEY (`character_id`) REFERENCES `characters` (`id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_pvp_private_characters` (
  `account` VARCHAR(160) NOT NULL,
  `job` BIGINT NOT NULL CHECK(job BETWEEN 0 AND 15),
  `grow_type` BIGINT NOT NULL CHECK(grow_type BETWEEN 0 AND 5),
  `character_id` BIGINT UNIQUE,
  `blocked_until` BIGINT NOT NULL CHECK(blocked_until>=0),
  `recreate_days` BIGINT NOT NULL CHECK(recreate_days BETWEEN 0 AND 36500),
  PRIMARY KEY (`account`, `job`, `grow_type`),
  FOREIGN KEY (`character_id`) REFERENCES `characters` (`id`) ON DELETE SET NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_operation_hope_reward_receipts` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `instance_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(instance_id)=32 AND instance_id NOT REGEXP BINARY '[^0-9a-f]' AND instance_id<>'00000000000000000000000000000000'),
  `acceptance_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(acceptance_id)=32 AND acceptance_id NOT REGEXP BINARY '[^0-9a-f]' AND acceptance_id<>'00000000000000000000000000000000'),
  `task_attempt` BIGINT NOT NULL CHECK(task_attempt>0),
  `maze_ordinal` BIGINT NOT NULL CHECK(maze_ordinal>=0),
  `quest_id` BIGINT NOT NULL CHECK(quest_id BETWEEN 1 AND 29999),
  `clear_epoch` BIGINT NOT NULL CHECK(clear_epoch>0),
  `generation` BIGINT NOT NULL CHECK(generation>0),
  `before_revision` BIGINT NOT NULL CHECK(before_revision>=0),
  `revision` BIGINT NOT NULL CHECK(revision=before_revision+1),
  `before_level` BIGINT NOT NULL CHECK(before_level BETWEEN 1 AND 95),
  `after_level` BIGINT NOT NULL CHECK(after_level BETWEEN before_level AND 95),
  `before_experience` BIGINT NOT NULL CHECK(before_experience>=0),
  `requested_experience` BIGINT NOT NULL CHECK(requested_experience BETWEEN 0 AND 2147483647),
  `after_experience` BIGINT NOT NULL CHECK(after_experience>=before_experience AND after_experience<=before_experience+requested_experience),
  `plan_snapshot` LONGTEXT NOT NULL CHECK(json_valid(plan_snapshot) AND LOWER(JSON_TYPE(plan_snapshot))='object'),
  `rewards` LONGTEXT NOT NULL CHECK(json_valid(rewards) AND LOWER(JSON_TYPE(rewards))='array'),
  `changed_items` LONGTEXT NOT NULL CHECK(json_valid(changed_items) AND LOWER(JSON_TYPE(changed_items))='array'),
  `created_at` BIGINT NOT NULL CHECK(created_at>=0),
  PRIMARY KEY (`character_id`, `instance_id`),
  UNIQUE (`character_id`, `acceptance_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_tag_evildom_configuration` (
  `account` VARCHAR(160) PRIMARY KEY,
  `revision` BIGINT NOT NULL CHECK(1=1 AND revision>0),
  `selected_team` BIGINT NOT NULL CHECK(1=1 AND selected_team BETWEEN 0 AND 2),
  `first0` BIGINT NOT NULL CHECK(1=1 AND first0 BETWEEN 0 AND 65535),
  `second0` BIGINT NOT NULL CHECK(1=1 AND second0 BETWEEN 0 AND 65535),
  `first1` BIGINT NOT NULL CHECK(1=1 AND first1 BETWEEN 0 AND 65535),
  `second1` BIGINT NOT NULL CHECK(1=1 AND second1 BETWEEN 0 AND 65535),
  `first2` BIGINT NOT NULL CHECK(1=1 AND first2 BETWEEN 0 AND 65535),
  `second2` BIGINT NOT NULL CHECK(1=1 AND second2 BETWEEN 0 AND 65535),
  CHECK((first0=0 AND second0=0) OR (first0>0 AND second0>0 AND first0<>second0)),
  CHECK((first1=0 AND second1=0) OR (first1>0 AND second1>0 AND first1<>second1)),
  CHECK((first2=0 AND second2=0) OR (first2>0 AND second2>0 AND first2<>second2))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_tag_evildom_clearances` (
  `receipt` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(receipt)>0),
  `account` VARCHAR(160) NOT NULL,
  `day` BIGINT NOT NULL CHECK(1=1 AND day>0),
  `week` BIGINT NOT NULL CHECK(1=1 AND week>0),
  `first` BIGINT NOT NULL CHECK(1=1 AND first BETWEEN 1 AND 65535),
  `second` BIGINT NOT NULL CHECK(1=1 AND second BETWEEN 1 AND 65535 AND second<>first),
  PRIMARY KEY (`account`, `receipt`),
  KEY `__fk_ref_0` (`account`, `receipt`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_tag_evildom_runs` (
  `account` VARCHAR(160) NOT NULL,
  `instance_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(instance_id)=32),
  `first` BIGINT NOT NULL CHECK(1=1 AND first BETWEEN 1 AND 65535),
  `second` BIGINT NOT NULL CHECK(1=1 AND second BETWEEN 1 AND 65535 AND second<>first),
  `task_attempt` BIGINT NOT NULL CHECK(1=1 AND task_attempt>0),
  `configuration_revision` BIGINT NOT NULL CHECK(1=1 AND configuration_revision>0),
  `team_index` BIGINT NOT NULL CHECK(1=1 AND team_index BETWEEN 0 AND 2),
  `dungeon_id` BIGINT NOT NULL CHECK(dungeon_id IN(9608,400000095)),
  `resource_key` LONGTEXT NOT NULL CHECK(CHAR_LENGTH(resource_key)=64),
  `admitted_at` BIGINT NOT NULL CHECK(1=1 AND admitted_at>=0),
  `clearance_receipt` VARCHAR(160),
  `clear_event` LONGTEXT CHECK(clear_event IS NULL OR CHAR_LENGTH(clear_event)=32),
  `reward_json` LONGTEXT CHECK(reward_json IS NULL OR json_valid(reward_json)),
  `cleared_at` BIGINT CHECK(cleared_at IS NULL OR (1=1 AND cleared_at>=0)),
  `elapsed_ms` BIGINT CHECK(elapsed_ms IS NULL OR (1=1 AND elapsed_ms>=0)),
  `mail_id` BIGINT CHECK(mail_id IS NULL OR (1=1 AND mail_id>=0)),
  PRIMARY KEY (`account`, `instance_id`),
  UNIQUE (`first`, `task_attempt`),
  CHECK((clearance_receipt IS NULL AND clear_event IS NULL AND reward_json IS NULL AND cleared_at IS NULL AND elapsed_ms IS NULL AND mail_id IS NULL) OR (clearance_receipt IS NOT NULL AND clearance_receipt=instance_id AND clear_event IS NOT NULL AND reward_json IS NOT NULL AND cleared_at IS NOT NULL AND elapsed_ms IS NOT NULL AND mail_id IS NOT NULL)),
  FOREIGN KEY (`account`, `clearance_receipt`) REFERENCES `account_tag_evildom_clearances` (`account`, `receipt`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_boss_selection_buff` (
  `character_id` BIGINT PRIMARY KEY,
  `account` VARCHAR(160) NOT NULL,
  `state_json` LONGTEXT NOT NULL CHECK(json_valid(state_json) AND LOWER(JSON_TYPE(state_json))='object'),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_luke_normal_progress` (
  `character_id` BIGINT PRIMARY KEY,
  `account` VARCHAR(160) NOT NULL,
  `day` BIGINT NOT NULL CHECK(1=1 AND day BETWEEN 10000101 AND 99991231),
  `progress` BIGINT NOT NULL CHECK(1=1 AND progress BETWEEN 0 AND 6),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_luke_normal_drop_claims` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `day` BIGINT NOT NULL CHECK(1=1 AND day BETWEEN 10000101 AND 99991231),
  `source_monster_id` BIGINT NOT NULL CHECK(1=1 AND source_monster_id>0),
  `first_event_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(first_event_id)=32),
  `first_instance_id` LONGTEXT NOT NULL CHECK(CHAR_LENGTH(first_instance_id)=32),
  PRIMARY KEY (`character_id`, `day`, `source_monster_id`),
  UNIQUE (`character_id`, `first_event_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_dazzlement_tower_bindings` (
  `account` VARCHAR(160) NOT NULL,
  `slot` BIGINT NOT NULL CHECK(1=1 AND slot BETWEEN 1 AND 5),
  `week` BIGINT NOT NULL CHECK(1=1 AND week BETWEEN 10000101 AND 99991231),
  `character_id` BIGINT UNIQUE,
  `last_entry_day` BIGINT NOT NULL CHECK(1=1 AND last_entry_day>=0),
  PRIMARY KEY (`account`, `slot`),
  FOREIGN KEY (`character_id`) REFERENCES `characters` (`id`) ON DELETE SET NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_raid_reward_receipts` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `instance_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(instance_id)=32 AND instance_id NOT REGEXP BINARY '[^0-9a-f]' AND instance_id<>'00000000000000000000000000000000'),
  `phase` BIGINT NOT NULL CHECK(phase BETWEEN 0 AND 126),
  `kind` BIGINT NOT NULL CHECK(kind BETWEEN 0 AND 255),
  `card` BIGINT NOT NULL CHECK(card BETWEEN 0 AND 255),
  `week_key` BIGINT NOT NULL CHECK(week_key>0),
  `final_phase` BIGINT NOT NULL CHECK(final_phase IN(0,1)),
  `plan_json` LONGTEXT NOT NULL CHECK(json_valid(plan_json) AND LOWER(JSON_TYPE(plan_json))='object'),
  `mail_ids` LONGTEXT NOT NULL CHECK(json_valid(mail_ids) AND LOWER(JSON_TYPE(mail_ids))='array'),
  `created_at` BIGINT NOT NULL CHECK(created_at>=0),
  `raid_type` BIGINT NOT NULL DEFAULT 0 CHECK(raid_type IN(0,1,2,3)),
  `reward_epoch` BIGINT NOT NULL DEFAULT 0 CHECK(1=1 AND reward_epoch>=0),
  PRIMARY KEY (`character_id`, `instance_id`, `phase`, `kind`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_raid_runs` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `instance_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(instance_id)=32 AND instance_id NOT REGEXP BINARY '[^0-9a-f]' AND instance_id<>'00000000000000000000000000000000'),
  `raid_type` BIGINT NOT NULL CHECK(raid_type IN(0,1,2,3)),
  `source` LONGTEXT NOT NULL CHECK(CHAR_LENGTH(source)>0),
  `admitted_at` BIGINT NOT NULL CHECK(admitted_at>=0),
  `state` BIGINT NOT NULL CHECK(state IN(0,1,2)),
  `phase0_event` LONGTEXT,
  `phase0_anchor` BIGINT,
  `phase0_receipt` LONGTEXT,
  `phase1_event` LONGTEXT,
  `phase1_anchor` BIGINT,
  `phase1_receipt` LONGTEXT,
  `clear_week` BIGINT,
  `guild_id` BIGINT CHECK(guild_id BETWEEN 0 AND 4294967295),
  `guild_joined_at` BIGINT CHECK((guild_id IS NULL AND guild_joined_at IS NULL) OR (guild_id IS NOT NULL AND guild_joined_at IS NOT NULL AND ((guild_id=0 AND guild_joined_at=0) OR (guild_id>0 AND guild_joined_at>=0)))),
  `entry_epoch` BIGINT NOT NULL DEFAULT 0 CHECK(1=1 AND entry_epoch>=0),
  `reward_epoch` BIGINT NOT NULL DEFAULT 0 CHECK(1=1 AND reward_epoch>=0),
  PRIMARY KEY (`character_id`, `instance_id`),
  CHECK((phase0_event IS NULL AND phase0_anchor IS NULL AND phase0_receipt IS NULL) OR (phase0_event IS NOT NULL AND phase0_anchor IS NOT NULL AND phase0_receipt IS NOT NULL AND CHAR_LENGTH(phase0_event)=32 AND phase0_anchor>=0 AND json_valid(phase0_receipt) AND LOWER(JSON_TYPE(phase0_receipt))='object')),
  CHECK((phase1_event IS NULL AND phase1_anchor IS NULL AND phase1_receipt IS NULL) OR (phase1_event IS NOT NULL AND phase1_anchor IS NOT NULL AND phase1_receipt IS NOT NULL AND CHAR_LENGTH(phase1_event)=32 AND phase1_anchor>=0 AND json_valid(phase1_receipt) AND LOWER(JSON_TYPE(phase1_receipt))='object')),
  CHECK((state=2 AND clear_week IS NOT NULL AND clear_week>0 AND ((raid_type=2 AND phase0_event IS NOT NULL AND phase1_event IS NULL) OR (raid_type<>2 AND phase1_event IS NOT NULL))) OR (state<>2 AND clear_week IS NULL)),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE,
  KEY `__fk_ref_0` (`character_id`, `instance_id`),
  `__u_character_raid_active_0` BIGINT GENERATED ALWAYS AS (IF(state=0, `character_id`, NULL)) VIRTUAL,
  `__u_character_raid_active_1` BIGINT GENERATED ALWAYS AS (IF(state=0, `raid_type`, NULL)) VIRTUAL,
  UNIQUE KEY `character_raid_active` (`__u_character_raid_active_0`, `__u_character_raid_active_1`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_fatigue_reset_days` (
  `character_id` BIGINT PRIMARY KEY,
  `service_day` BIGINT NOT NULL CHECK(1=1 AND service_day BETWEEN 1 AND 3652058),
  FOREIGN KEY (`character_id`) REFERENCES `character_fatigue` (`character_id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_server_item_usage` (
  `character_id` BIGINT PRIMARY KEY,
  `state_json` LONGTEXT NOT NULL CHECK(json_valid(state_json) AND LOWER(JSON_TYPE(state_json))='object'),
  FOREIGN KEY (`character_id`) REFERENCES `characters` (`id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_server_item_refills` (
  `account` VARCHAR(160) NOT NULL,
  `item_id` BIGINT NOT NULL CHECK(item_id>0),
  `service_day` BIGINT NOT NULL CHECK(service_day BETWEEN 1 AND 3652058),
  `character_id` BIGINT NOT NULL CHECK(character_id BETWEEN 1 AND 65535),
  `completed` BIGINT NOT NULL CHECK(completed IN (0,1)),
  PRIMARY KEY (`account`, `item_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `marriage_records` (
  `marriage_id` VARCHAR(160) PRIMARY KEY CHECK(CHAR_LENGTH(marriage_id)=32 AND marriage_id NOT REGEXP BINARY '[^0-9a-f]'),
  `context_id` BIGINT NOT NULL UNIQUE CHECK(1=1 AND context_id BETWEEN 1 AND 4294967295),
  `revision` BIGINT NOT NULL CHECK(1=1 AND revision>0),
  `first_id` BIGINT NOT NULL CHECK(1=1 AND first_id BETWEEN 1 AND 65535),
  `second_id` BIGINT NOT NULL CHECK(1=1 AND second_id BETWEEN 1 AND 65535 AND second_id<>first_id),
  `first_account` LONGTEXT NOT NULL CHECK(CHAR_LENGTH(first_account)>0),
  `second_account` LONGTEXT NOT NULL CHECK(CHAR_LENGTH(second_account)>0),
  `state` BIGINT NOT NULL CHECK(1=1 AND state BETWEEN 0 AND 4),
  `created_at` BIGINT NOT NULL CHECK(1=1 AND created_at>=0),
  `ended_at` BIGINT NOT NULL CHECK(1=1 AND ended_at>=0),
  `aggregate_json` LONGTEXT NOT NULL CHECK(json_valid(aggregate_json) AND LOWER(JSON_TYPE(aggregate_json))='object'),
  CHECK((state=0 AND ended_at>=created_at) OR (state<>0 AND ended_at=0)),
  KEY `__fk_ref_0` (`marriage_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `marriage_active_members` (
  `character_id` BIGINT PRIMARY KEY,
  `marriage_id` VARCHAR(160) NOT NULL,
  FOREIGN KEY (`character_id`) REFERENCES `characters` (`id`),
  FOREIGN KEY (`marriage_id`) REFERENCES `marriage_records` (`marriage_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `imperial_arena_daily_routes` (
  `day` BIGINT NOT NULL PRIMARY KEY CHECK(day>=20000101),
  `route_json` LONGTEXT NOT NULL CHECK(json_valid(route_json) AND LOWER(JSON_TYPE(route_json))='object')
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_imperial_arena_configuration` (
  `account` VARCHAR(160) NOT NULL PRIMARY KEY,
  `revision` BIGINT NOT NULL CHECK(1=1 AND revision>0),
  `first` BIGINT NOT NULL CHECK(first BETWEEN 0 AND 65535),
  `second` BIGINT NOT NULL CHECK(second BETWEEN 0 AND 65535),
  CHECK((first=0 AND second=0) OR (first>0 AND second>0 AND first<>second))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_imperial_arena_days` (
  `account` VARCHAR(160) NOT NULL,
  `day` BIGINT NOT NULL CHECK(day>=20000101),
  `mode` BIGINT NOT NULL CHECK(mode IN(1,2)),
  `hard_round` BIGINT NOT NULL DEFAULT 0 CHECK(hard_round BETWEEN 0 AND 7),
  PRIMARY KEY (`account`, `day`),
  KEY `__fk_ref_0` (`account`, `day`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_imperial_arena_runs` (
  `account` VARCHAR(160) NOT NULL,
  `instance_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(instance_id)=32),
  `day` BIGINT NOT NULL,
  `week` BIGINT NOT NULL,
  `mode` BIGINT NOT NULL CHECK(mode IN(1,2)),
  `first` BIGINT NOT NULL CHECK(first BETWEEN 1 AND 65535),
  `second` BIGINT NOT NULL CHECK(second BETWEEN 1 AND 65535 AND second<>first),
  `configuration_revision` BIGINT NOT NULL CHECK(configuration_revision>0),
  `task_attempt` BIGINT NOT NULL CHECK(task_attempt>0),
  `admitted_at` BIGINT NOT NULL CHECK(admitted_at>=0),
  `minimum_clear_ms` BIGINT NOT NULL CHECK(minimum_clear_ms>0),
  `team_json` LONGTEXT NOT NULL CHECK(json_valid(team_json) AND JSON_LENGTH(team_json)=4),
  `route_json` LONGTEXT NOT NULL CHECK(json_valid(route_json)),
  `cleared_round` BIGINT NOT NULL DEFAULT 0 CHECK(cleared_round BETWEEN 0 AND 7),
  `events_json` LONGTEXT NOT NULL DEFAULT '[]' CHECK(json_valid(events_json)),
  `elapsed_ms` BIGINT CHECK(elapsed_ms IS NULL OR elapsed_ms>=0),
  `closed` BIGINT NOT NULL DEFAULT 0 CHECK(closed IN(0,1)),
  `ranked_week` BIGINT,
  PRIMARY KEY (`account`, `instance_id`),
  UNIQUE (`first`, `task_attempt`),
  FOREIGN KEY (`account`, `day`) REFERENCES `account_imperial_arena_days` (`account`, `day`),
  KEY `__fk_ref_0` (`account`, `instance_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_imperial_arena_rewards` (
  `account` VARCHAR(160) NOT NULL,
  `day` BIGINT NOT NULL,
  `monster` BIGINT NOT NULL CHECK(monster>0),
  `instance_id` VARCHAR(160) NOT NULL,
  `event_id` LONGTEXT NOT NULL CHECK(CHAR_LENGTH(event_id)=32),
  `reward_json` LONGTEXT NOT NULL CHECK(json_valid(reward_json)),
  `mail_id` BIGINT NOT NULL CHECK(mail_id>=0),
  PRIMARY KEY (`account`, `day`, `monster`),
  FOREIGN KEY (`account`, `instance_id`) REFERENCES `account_imperial_arena_runs` (`account`, `instance_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_imperial_arena_challenge_claims` (
  `account` VARCHAR(160) NOT NULL,
  `week` BIGINT NOT NULL CHECK(week>=20000101),
  `instance_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(instance_id)=32),
  `mail_id` BIGINT NOT NULL CHECK(mail_id>=0),
  `reward_json` LONGTEXT NOT NULL CHECK(json_valid(reward_json)),
  PRIMARY KEY (`account`, `week`),
  FOREIGN KEY (`account`, `instance_id`) REFERENCES `account_imperial_arena_runs` (`account`, `instance_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_tag_evildom_challenges` (
  `account` VARCHAR(160) NOT NULL,
  `day` BIGINT NOT NULL CHECK(day>0),
  `week` BIGINT NOT NULL CHECK(week>0),
  `team_index` BIGINT NOT NULL CHECK(team_index BETWEEN 0 AND 2),
  `maze_ordinal` BIGINT NOT NULL CHECK(maze_ordinal BETWEEN 0 AND 4),
  `dungeon_id` BIGINT NOT NULL CHECK(dungeon_id IN(9608,400000095)),
  `instance_id` LONGTEXT NOT NULL CHECK(CHAR_LENGTH(instance_id)=32),
  `first` BIGINT NOT NULL CHECK(first BETWEEN 1 AND 65535),
  `second` BIGINT NOT NULL CHECK(second BETWEEN 1 AND 65535 AND second<>first),
  `admitted_at` BIGINT NOT NULL CHECK(admitted_at>=0),
  `sequence` BIGINT NOT NULL CHECK(sequence>0),
  `state` BIGINT NOT NULL CHECK(state BETWEEN 0 AND 2),
  PRIMARY KEY (`account`, `day`, `team_index`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_evildom_war_rewards` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `battle_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(battle_id)=32),
  `instance_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(instance_id)=32),
  `task_attempt` BIGINT NOT NULL CHECK(task_attempt>0),
  `dungeon_id` BIGINT NOT NULL CHECK(dungeon_id>0),
  `mode` BIGINT NOT NULL CHECK(mode BETWEEN 0 AND 2),
  `created_at` BIGINT NOT NULL CHECK(created_at>=0),
  `reward_json` LONGTEXT NOT NULL CHECK(json_valid(reward_json)),
  `mail_ids` LONGTEXT NOT NULL CHECK(json_valid(mail_ids)),
  `delivered` BIGINT NOT NULL DEFAULT 0 CHECK(delivered IN(0,1)),
  PRIMARY KEY (`character_id`, `battle_id`),
  UNIQUE (`character_id`, `instance_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `evildom_war_battles` (
  `battle_id` VARCHAR(160) PRIMARY KEY NOT NULL CHECK(CHAR_LENGTH(battle_id)=32),
  `revision` BIGINT NOT NULL CHECK(revision>=0),
  `deadline` BIGINT NOT NULL CHECK(deadline>=0),
  `checkpoint_json` LONGTEXT NOT NULL CHECK(json_valid(checkpoint_json)),
  KEY `__fk_ref_0` (`battle_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_evildom_war_seats` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `battle_id` VARCHAR(160) NOT NULL,
  `binding_token` LONGTEXT NOT NULL CHECK(CHAR_LENGTH(binding_token)=32),
  `state` BIGINT NOT NULL DEFAULT 0 CHECK(state BETWEEN 0 AND 3),
  `reconnect_until` BIGINT CHECK(reconnect_until>=0),
  `payment_json` LONGTEXT NOT NULL CHECK(json_valid(payment_json)),
  `latest_instance` LONGTEXT NOT NULL CHECK(CHAR_LENGTH(latest_instance)=32),
  PRIMARY KEY (`character_id`, `battle_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`),
  FOREIGN KEY (`battle_id`) REFERENCES `evildom_war_battles` (`battle_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_evildom_war_guides` (
  `account` VARCHAR(160) NOT NULL,
  `slot` BIGINT NOT NULL CHECK(slot BETWEEN 0 AND 1),
  `week` BIGINT NOT NULL CHECK(week>0),
  `character_id` BIGINT NOT NULL CHECK(character_id BETWEEN 1 AND 65535),
  PRIMARY KEY (`account`, `slot`),
  UNIQUE (`account`, `character_id`),
  FOREIGN KEY (`account`) REFERENCES `accounts` (`account_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_evildom_war_hidden_rewards` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `battle_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(battle_id)=32),
  `reward_json` LONGTEXT NOT NULL CHECK(json_valid(reward_json)),
  `mail_ids` LONGTEXT NOT NULL CHECK(json_valid(mail_ids)),
  PRIMARY KEY (`character_id`, `battle_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_dungeon_incount_extra` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `dungeon` BIGINT NOT NULL CHECK(dungeon>0),
  `day` BIGINT NOT NULL,
  `daily_extra` BIGINT NOT NULL CHECK(daily_extra BETWEEN 0 AND 1000000),
  `week` BIGINT NOT NULL,
  `weekly_extra` BIGINT NOT NULL CHECK(weekly_extra BETWEEN 0 AND 1000000),
  PRIMARY KEY (`character_id`, `dungeon`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_settings` (
  `guild_id` BIGINT PRIMARY KEY,
  `revision` BIGINT NOT NULL DEFAULT 0 CHECK(revision>=0),
  `promotion` LONGTEXT NOT NULL DEFAULT '',
  `tags` BIGINT NOT NULL DEFAULT 0 CHECK(tags>=0 AND tags<=4294967295),
  `join_mode` BIGINT NOT NULL DEFAULT 0 CHECK(join_mode IN(0,1)),
  `webpage` BIGINT NOT NULL DEFAULT 0 CHECK(webpage IN(0,1)),
  FOREIGN KEY (`guild_id`) REFERENCES `guilds` (`guild_id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_roles` (
  `guild_id` BIGINT NOT NULL,
  `grade` BIGINT NOT NULL CHECK(grade BETWEEN 1 AND 5),
  `permissions` BIGINT NOT NULL CHECK(permissions BETWEEN 0 AND 524287),
  `name` LONGTEXT NOT NULL,
  PRIMARY KEY (`guild_id`, `grade`),
  FOREIGN KEY (`guild_id`) REFERENCES `guilds` (`guild_id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_membership_cooldowns` (
  `character_id` BIGINT PRIMARY KEY,
  `until_unix` BIGINT NOT NULL CHECK(until_unix>=0),
  FOREIGN KEY (`character_id`) REFERENCES `characters` (`id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_applications` (
  `guild_id` BIGINT NOT NULL,
  `character_id` BIGINT NOT NULL,
  `message` LONGTEXT NOT NULL DEFAULT '',
  `region` BIGINT NOT NULL CHECK(region BETWEEN 0 AND 249),
  `created_at_unix` BIGINT NOT NULL CHECK(created_at_unix>=0),
  PRIMARY KEY (`guild_id`, `character_id`),
  FOREIGN KEY (`guild_id`) REFERENCES `guilds` (`guild_id`) ON DELETE CASCADE,
  FOREIGN KEY (`character_id`) REFERENCES `characters` (`id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_cargo_state` (
  `guild_id` BIGINT PRIMARY KEY,
  `revision` BIGINT NOT NULL DEFAULT 0 CHECK(revision>=0),
  `capacity` BIGINT NOT NULL DEFAULT 8 CHECK(capacity BETWEEN 8 AND 56),
  FOREIGN KEY (`guild_id`) REFERENCES `guilds` (`guild_id`) ON DELETE CASCADE,
  KEY `__fk_ref_0` (`guild_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_cargo_slots` (
  `guild_id` BIGINT NOT NULL,
  `slot_index` BIGINT NOT NULL CHECK(slot_index BETWEEN 0 AND 55),
  `item_uid` BIGINT NOT NULL UNIQUE,
  `account` VARCHAR(160) GENERATED ALWAYS AS ('guild:' || guild_id) STORED,
  `owner_character_id` BIGINT NOT NULL DEFAULT 0 CHECK(owner_character_id=0),
  PRIMARY KEY (`guild_id`, `slot_index`),
  FOREIGN KEY (`account`, `owner_character_id`, `item_uid`) REFERENCES `character_inventory_items` (`account`, `owner_character_id`, `item_uid`) ON DELETE RESTRICT,
  FOREIGN KEY (`guild_id`) REFERENCES `guild_cargo_state` (`guild_id`) ON DELETE RESTRICT
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_cargo_history` (
  `id` BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY,
  `guild_id` BIGINT NOT NULL,
  `created_at_unix` BIGINT NOT NULL CHECK(created_at_unix BETWEEN 0 AND 4294967295),
  `kind` BIGINT NOT NULL CHECK(kind IN(1,2)),
  `name` LONGTEXT NOT NULL,
  `item_core` LONGTEXT NOT NULL CHECK(json_valid(item_core)),
  `moved_count` BIGINT NOT NULL CHECK(moved_count>0),
  FOREIGN KEY (`guild_id`) REFERENCES `guilds` (`guild_id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_cargo_receipts` (
  `request_id` VARCHAR(160) PRIMARY KEY CHECK(CHAR_LENGTH(request_id)=64 AND request_id NOT REGEXP BINARY '[^0-9A-Fa-f]'),
  `fingerprint` LONGTEXT NOT NULL CHECK(CHAR_LENGTH(fingerprint)=64),
  `account` LONGTEXT NOT NULL,
  `character_id` BIGINT NOT NULL,
  `guild_id` BIGINT NOT NULL,
  `revision` BIGINT NOT NULL CHECK(revision>0),
  `destination_slot` BIGINT NOT NULL CHECK(destination_slot>=0),
  `created_at_unix` BIGINT NOT NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_economy` (
  `guild_id` BIGINT PRIMARY KEY,
  `member_limit` BIGINT NOT NULL DEFAULT 300 CHECK(member_limit IN (300,500,700,1000)),
  FOREIGN KEY (`guild_id`) REFERENCES `guilds` (`guild_id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_benefits` (
  `guild_id` BIGINT NOT NULL,
  `type` BIGINT NOT NULL CHECK(type IN (1,3,5,7)),
  `value` BIGINT NOT NULL CHECK(value BETWEEN 0 AND 4294967295),
  `expires_unix` BIGINT NOT NULL CHECK(expires_unix BETWEEN 0 AND 2147483647),
  PRIMARY KEY (`guild_id`, `type`),
  FOREIGN KEY (`guild_id`) REFERENCES `guilds` (`guild_id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_economy_receipts` (
  `request_id` VARCHAR(160) PRIMARY KEY CHECK(CHAR_LENGTH(request_id)=64),
  `account` LONGTEXT NOT NULL,
  `character_id` BIGINT NOT NULL,
  `guild_id` BIGINT NOT NULL,
  `operation` BIGINT NOT NULL CHECK(operation IN (1,2)),
  `content_id` BIGINT NOT NULL,
  `source_uid` BIGINT NOT NULL DEFAULT 0,
  `source_slot` BIGINT NOT NULL DEFAULT 0,
  `amount` BIGINT NOT NULL CHECK(amount>0),
  `created_at_unix` BIGINT NOT NULL CHECK(created_at_unix BETWEEN 1 AND 2147483647)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_mileage_history` (
  `id` BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY,
  `guild_id` BIGINT NOT NULL,
  `character_id` BIGINT NOT NULL,
  `character_name` LONGTEXT NOT NULL,
  `kind` BIGINT NOT NULL CHECK(kind IN (3,5,8)),
  `content_id` BIGINT NOT NULL,
  `amount` BIGINT NOT NULL CHECK(amount BETWEEN 1 AND 2147483647),
  `created_at_unix` BIGINT NOT NULL CHECK(created_at_unix BETWEEN 1 AND 2147483647),
  FOREIGN KEY (`guild_id`) REFERENCES `guilds` (`guild_id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_economy_events` (
  `event_id` VARCHAR(160) PRIMARY KEY,
  `character_id` BIGINT NOT NULL,
  `guild_id` BIGINT NOT NULL,
  `amount` BIGINT NOT NULL CHECK(amount BETWEEN 0 AND 2147483647)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_appearance` (
  `guild_id` BIGINT PRIMARY KEY,
  `mark` BIGINT NOT NULL DEFAULT 0 CHECK(mark BETWEEN 0 AND 4294967295),
  `aura_mark` BIGINT NOT NULL DEFAULT 4294967295 CHECK(aura_mark BETWEEN 0 AND 4294967295),
  `aura_frame` BIGINT NOT NULL DEFAULT 4294967295 CHECK(aura_frame BETWEEN 0 AND 4294967295),
  CHECK((aura_mark=4294967295)=(aura_frame=4294967295)),
  FOREIGN KEY (`guild_id`) REFERENCES `guilds` (`guild_id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_attendance` (
  `character_id` BIGINT NOT NULL,
  `guild_id` BIGINT NOT NULL,
  `joined_at_unix` BIGINT NOT NULL CHECK(joined_at_unix>=0),
  `business_day_unix` BIGINT NOT NULL,
  `observed_at_unix` BIGINT NOT NULL CHECK(observed_at_unix>0 AND observed_at_unix>=joined_at_unix),
  PRIMARY KEY (`guild_id`, `business_day_unix`, `character_id`, `joined_at_unix`),
  FOREIGN KEY (`character_id`) REFERENCES `characters` (`id`) ON DELETE CASCADE,
  FOREIGN KEY (`guild_id`) REFERENCES `guilds` (`guild_id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_teleport_receipts` (
  `request_id` VARCHAR(160) PRIMARY KEY CHECK(CHAR_LENGTH(request_id)=64),
  `account` LONGTEXT NOT NULL,
  `character_id` BIGINT NOT NULL,
  `guild_id` BIGINT NOT NULL,
  `joined_at_unix` BIGINT NOT NULL,
  `participants` LONGTEXT NOT NULL,
  `destination` LONGTEXT NOT NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_request_claims` (
  `request_id` VARCHAR(160) PRIMARY KEY CHECK(CHAR_LENGTH(request_id)=64),
  `kind` BIGINT NOT NULL CHECK(kind BETWEEN 1 AND 7),
  `account` LONGTEXT NOT NULL,
  `character_id` BIGINT NOT NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_experience_receipts` (
  `character_id` BIGINT NOT NULL,
  `event_id` VARCHAR(160) NOT NULL,
  `bonuses` LONGTEXT NOT NULL,
  PRIMARY KEY (`character_id`, `event_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_contribution_events` (
  `event_id` VARCHAR(160) PRIMARY KEY,
  `character_id` BIGINT NOT NULL,
  `guild_id` BIGINT,
  `joined_at_unix` BIGINT NOT NULL CHECK(joined_at_unix>=0),
  `source` BIGINT NOT NULL CHECK(source BETWEEN 1 AND 7),
  `business_day_unix` BIGINT NOT NULL,
  `week_start_unix` BIGINT NOT NULL,
  `points` BIGINT NOT NULL CHECK(points>=0),
  `created_at_unix` BIGINT NOT NULL CHECK(created_at_unix>0),
  FOREIGN KEY (`character_id`) REFERENCES `characters` (`id`) ON DELETE CASCADE,
  FOREIGN KEY (`guild_id`) REFERENCES `guilds` (`guild_id`) ON DELETE SET NULL,
  `__u_ux_guild_contribution_daily_0` BIGINT GENERATED ALWAYS AS (IF(source IN (1,2), `character_id`, NULL)) VIRTUAL,
  `__u_ux_guild_contribution_daily_1` BIGINT GENERATED ALWAYS AS (IF(source IN (1,2), `business_day_unix`, NULL)) VIRTUAL,
  `__u_ux_guild_contribution_daily_2` BIGINT GENERATED ALWAYS AS (IF(source IN (1,2), `source`, NULL)) VIRTUAL,
  UNIQUE KEY `ux_guild_contribution_daily` (`__u_ux_guild_contribution_daily_0`, `__u_ux_guild_contribution_daily_1`, `__u_ux_guild_contribution_daily_2`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_contribution_settlements` (
  `guild_id` BIGINT NOT NULL,
  `character_id` BIGINT NOT NULL,
  `joined_at_unix` BIGINT NOT NULL CHECK(joined_at_unix>=0),
  `week_start_unix` BIGINT NOT NULL,
  `points` BIGINT NOT NULL CHECK(points>0),
  `coins` BIGINT NOT NULL CHECK(coins>0),
  `settled_at_unix` BIGINT NOT NULL CHECK(settled_at_unix>0),
  PRIMARY KEY (`guild_id`, `character_id`, `joined_at_unix`, `week_start_unix`),
  FOREIGN KEY (`guild_id`) REFERENCES `guilds` (`guild_id`) ON DELETE CASCADE,
  FOREIGN KEY (`character_id`) REFERENCES `characters` (`id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_npc_progress` (
  `guild_id` BIGINT NOT NULL,
  `npc_id` BIGINT NOT NULL,
  `level` BIGINT NOT NULL CHECK(level BETWEEN 1 AND 5),
  `upgrade_target` BIGINT NOT NULL DEFAULT 0 CHECK(upgrade_target BETWEEN 0 AND 5),
  `upgrade_until` BIGINT NOT NULL DEFAULT 0 CHECK(upgrade_until BETWEEN 0 AND 2147483647),
  `contract_until` BIGINT NOT NULL DEFAULT 0 CHECK(contract_until BETWEEN 0 AND 2147483647),
  PRIMARY KEY (`guild_id`, `npc_id`),
  CHECK((upgrade_target=0 AND upgrade_until=0) OR (upgrade_target=level+1 AND upgrade_until>0)),
  FOREIGN KEY (`guild_id`) REFERENCES `guilds` (`guild_id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_npc_receipts` (
  `request_id` VARCHAR(160) PRIMARY KEY CHECK(CHAR_LENGTH(request_id)=64),
  `account` LONGTEXT NOT NULL,
  `character_id` BIGINT NOT NULL,
  `guild_id` BIGINT NOT NULL,
  `joined_at` BIGINT NOT NULL,
  `npc_id` BIGINT NOT NULL,
  `action` BIGINT NOT NULL,
  `argument` BIGINT NOT NULL,
  `deadline` BIGINT NOT NULL,
  KEY `__fk_ref_0` (`request_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_growth_item_receipts` (
  `request_id` VARCHAR(160) PRIMARY KEY CHECK(CHAR_LENGTH(request_id)=64),
  `account` LONGTEXT NOT NULL,
  `character_id` BIGINT NOT NULL,
  `guild_id` BIGINT NOT NULL CHECK(guild_id>0),
  `joined_at_unix` BIGINT NOT NULL CHECK(joined_at_unix>=0),
  `source_uid` BIGINT NOT NULL CHECK(source_uid>0),
  `source_slot` BIGINT NOT NULL CHECK(source_slot>=0),
  `item_id` BIGINT NOT NULL CHECK(item_id>0),
  `amount` BIGINT NOT NULL CHECK(amount>0),
  `before_experience` BIGINT NOT NULL CHECK(before_experience BETWEEN 0 AND 4294967295),
  `after_experience` BIGINT NOT NULL CHECK(after_experience BETWEEN 0 AND 4294967295),
  `before_level` BIGINT NOT NULL CHECK(before_level BETWEEN 1 AND 10),
  `after_level` BIGINT NOT NULL CHECK(after_level BETWEEN 1 AND 10),
  `created_at_unix` BIGINT NOT NULL CHECK(created_at_unix BETWEEN 1 AND 2147483647),
  CHECK(after_experience=before_experience+amount)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_npc_crafts` (
  `guild_id` BIGINT PRIMARY KEY,
  `npc_id` BIGINT NOT NULL CHECK(npc_id=400001060),
  `benefit_id` BIGINT NOT NULL CHECK(benefit_id>0),
  `public_funds` BIGINT NOT NULL CHECK(public_funds>0),
  `reward_count` BIGINT NOT NULL CHECK(reward_count>0),
  `deadline` BIGINT NOT NULL CHECK(deadline BETWEEN 1 AND 2147483647),
  `craft_id` VARCHAR(160) NOT NULL UNIQUE CHECK(CHAR_LENGTH(craft_id)=64),
  FOREIGN KEY (`guild_id`) REFERENCES `guilds` (`guild_id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_npc_craft_receipts` (
  `request_id` VARCHAR(160) PRIMARY KEY CHECK(CHAR_LENGTH(request_id)=64),
  `account` LONGTEXT NOT NULL,
  `character_id` BIGINT NOT NULL,
  `guild_id` BIGINT NOT NULL,
  `joined_at` BIGINT NOT NULL,
  `action` BIGINT NOT NULL CHECK(action IN (4,5)),
  `benefit_id` BIGINT NOT NULL,
  `craft_id` LONGTEXT NOT NULL CHECK(CHAR_LENGTH(craft_id)=64),
  `deadline` BIGINT NOT NULL CHECK(deadline BETWEEN 1 AND 2147483647)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_npc_craft_completions` (
  `craft_id` VARCHAR(160) PRIMARY KEY CHECK(CHAR_LENGTH(craft_id)=64),
  `guild_id` BIGINT NOT NULL,
  `benefit_id` BIGINT NOT NULL,
  `reward_count` BIGINT NOT NULL CHECK(reward_count>0),
  `before_crystal` BIGINT NOT NULL CHECK(before_crystal>=0),
  `after_crystal` BIGINT NOT NULL CHECK(after_crystal=before_crystal+reward_count),
  `completed_at` BIGINT NOT NULL CHECK(completed_at BETWEEN 1 AND 2147483647)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_recommended_channels` (
  `guild_id` BIGINT PRIMARY KEY,
  `region` BIGINT NOT NULL CHECK(1=1 AND region BETWEEN 0 AND 249),
  `channel` BIGINT NOT NULL CHECK(1=1 AND channel BETWEEN 1 AND 255),
  FOREIGN KEY (`guild_id`) REFERENCES `guilds` (`guild_id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `pvp_arena_match_results` (
  `match_id` VARCHAR(160) NOT NULL PRIMARY KEY CHECK(CHAR_LENGTH(match_id)=32 AND match_id NOT REGEXP BINARY '[^0-9a-f]' AND match_id<>'00000000000000000000000000000000'),
  `result_json` LONGTEXT NOT NULL CHECK(json_valid(result_json) AND LOWER(JSON_TYPE(result_json))='object'),
  `finished_at` BIGINT NOT NULL CHECK(finished_at>=0),
  KEY `__fk_ref_0` (`match_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_pvp_ratings` (
  `character_id` BIGINT NOT NULL PRIMARY KEY,
  `account` VARCHAR(160) NOT NULL,
  `revision` BIGINT NOT NULL CHECK(1=1 AND revision>0),
  `state_json` LONGTEXT NOT NULL CHECK(json_valid(state_json) AND LOWER(JSON_TYPE(state_json))='object'),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_pvp_rating_claims` (
  `sequence` BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY,
  `match_id` VARCHAR(160) NOT NULL,
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `rating_mode` BIGINT NOT NULL CHECK(1=1 AND rating_mode BETWEEN 0 AND 2),
  `outcome` BIGINT NOT NULL CHECK(1=1 AND outcome BETWEEN 0 AND 3),
  `receipt_json` LONGTEXT CHECK(receipt_json IS NULL OR json_valid(receipt_json) AND LOWER(JSON_TYPE(receipt_json))='object'),
  UNIQUE (`match_id`, `character_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`),
  FOREIGN KEY (`match_id`) REFERENCES `pvp_arena_match_results` (`match_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_pvp_total_teams` (
  `account` VARCHAR(160) NOT NULL PRIMARY KEY,
  `team_id` VARCHAR(160) NOT NULL UNIQUE CHECK(CHAR_LENGTH(team_id)=32 AND team_id NOT REGEXP BINARY '[^0-9a-f]' AND team_id<>'00000000000000000000000000000000'),
  `revision` BIGINT NOT NULL CHECK(1=1 AND revision>0),
  `name` VARCHAR(160) NOT NULL UNIQUE CHECK(CHAR_LENGTH(name) BETWEEN 2 AND 12),
  `first_id` BIGINT,
  `second_id` BIGINT,
  `third_id` BIGINT,
  CHECK(first_id IS NULL OR second_id IS NULL OR first_id<>second_id),
  CHECK(first_id IS NULL OR third_id IS NULL OR first_id<>third_id),
  CHECK(second_id IS NULL OR third_id IS NULL OR second_id<>third_id),
  FOREIGN KEY (`first_id`, `account`) REFERENCES `characters` (`id`, `account`),
  FOREIGN KEY (`second_id`, `account`) REFERENCES `characters` (`id`, `account`),
  FOREIGN KEY (`third_id`, `account`) REFERENCES `characters` (`id`, `account`),
  KEY `__fk_ref_0` (`team_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_beast_dungeon_entries` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `day` BIGINT NOT NULL CHECK(1=1 AND day>0),
  `dungeon_id` BIGINT NOT NULL CHECK(dungeon_id BETWEEN 310 AND 314),
  `used` BIGINT NOT NULL CHECK(used BETWEEN 0 AND 2),
  PRIMARY KEY (`character_id`, `day`, `dungeon_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_dungeon_progress` (
  `guild_id` BIGINT NOT NULL,
  `dungeon_id` BIGINT NOT NULL CHECK(dungeon_id BETWEEN 1 AND 4294967295),
  `clear_count` BIGINT NOT NULL CHECK(clear_count BETWEEN 0 AND 4294967295),
  `last_clear_unix` BIGINT NOT NULL CHECK(last_clear_unix>0),
  PRIMARY KEY (`guild_id`, `dungeon_id`),
  FOREIGN KEY (`guild_id`) REFERENCES `guilds` (`guild_id`) ON DELETE CASCADE,
  KEY `__fk_ref_0` (`guild_id`, `dungeon_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_dungeon_clear_receipts` (
  `guild_id` BIGINT NOT NULL,
  `instance_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(instance_id)=32 AND instance_id NOT REGEXP BINARY '[^0-9a-f]'),
  `dungeon_id` BIGINT NOT NULL CHECK(dungeon_id BETWEEN 1 AND 4294967295),
  `character_id` BIGINT NOT NULL CHECK(character_id BETWEEN 1 AND 65535),
  `joined_at_unix` BIGINT NOT NULL CHECK(joined_at_unix>=0),
  `committed_at_unix` BIGINT NOT NULL CHECK(committed_at_unix>0),
  PRIMARY KEY (`guild_id`, `instance_id`),
  FOREIGN KEY (`guild_id`) REFERENCES `guilds` (`guild_id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_guild_hongbao_purchases` (
  `character_id` BIGINT NOT NULL,
  `day_start_unix` BIGINT NOT NULL CHECK(day_start_unix>=0),
  `cera` BIGINT NOT NULL CHECK(cera BETWEEN 1 AND 2147483647),
  PRIMARY KEY (`character_id`, `day_start_unix`),
  FOREIGN KEY (`character_id`) REFERENCES `characters` (`id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_pvp_total_ratings` (
  `account` VARCHAR(160) NOT NULL PRIMARY KEY,
  `team_id` VARCHAR(160) NOT NULL UNIQUE,
  `revision` BIGINT NOT NULL CHECK(1=1 AND revision>0),
  `state_json` LONGTEXT NOT NULL CHECK(json_valid(state_json) AND LOWER(JSON_TYPE(state_json))='object'),
  FOREIGN KEY (`team_id`) REFERENCES `account_pvp_total_teams` (`team_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_pvp_total_rating_claims` (
  `sequence` BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY,
  `match_id` VARCHAR(160) NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `team_id` VARCHAR(160) NOT NULL,
  `outcome` BIGINT NOT NULL CHECK(1=1 AND outcome BETWEEN 0 AND 3),
  `receipt_json` LONGTEXT CHECK(receipt_json IS NULL OR json_valid(receipt_json) AND LOWER(JSON_TYPE(receipt_json))='object'),
  UNIQUE (`match_id`, `account`),
  FOREIGN KEY (`match_id`) REFERENCES `pvp_arena_match_results` (`match_id`),
  FOREIGN KEY (`team_id`) REFERENCES `account_pvp_total_teams` (`team_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_hongbao_records` (
  `record_id` BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY,
  `guild_id` BIGINT NOT NULL CHECK(guild_id>0),
  `sender_account` VARCHAR(160) NOT NULL,
  `sender_name` LONGTEXT NOT NULL,
  `item_id` BIGINT NOT NULL CHECK(item_id>0),
  `total` BIGINT NOT NULL CHECK(total>0),
  `remaining` BIGINT NOT NULL CHECK(remaining BETWEEN 0 AND total),
  `portions` BIGINT NOT NULL CHECK(portions BETWEEN 5 AND 30),
  `taken` BIGINT NOT NULL CHECK(taken BETWEEN 0 AND portions),
  `created_at` BIGINT NOT NULL CHECK(created_at>0),
  `expires_at` BIGINT NOT NULL CHECK(expires_at>created_at),
  `refunded` BIGINT NOT NULL DEFAULT 0 CHECK(refunded IN(0,1)),
  KEY `__fk_ref_0` (`record_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_hongbao_claims` (
  `record_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `character_id` BIGINT NOT NULL CHECK(character_id BETWEEN 1 AND 65535),
  `name` LONGTEXT NOT NULL,
  `level` BIGINT NOT NULL CHECK(level BETWEEN 1 AND 255),
  `amount` BIGINT NOT NULL CHECK(amount>0),
  `ordinal` BIGINT NOT NULL CHECK(ordinal BETWEEN 0 AND 29),
  `day_start_unix` BIGINT NOT NULL,
  `created_at` BIGINT NOT NULL CHECK(created_at>0),
  PRIMARY KEY (`record_id`, `account`),
  UNIQUE (`record_id`, `ordinal`),
  FOREIGN KEY (`record_id`) REFERENCES `guild_hongbao_records` (`record_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_ranking_party_clears` (
  `guild_id` BIGINT NOT NULL,
  `instance_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(instance_id)=32),
  `dungeon_id` BIGINT NOT NULL CHECK(dungeon_id>0),
  `members` BIGINT NOT NULL CHECK(members BETWEEN 2 AND 4),
  `created_at` BIGINT NOT NULL CHECK(created_at>0),
  PRIMARY KEY (`guild_id`, `instance_id`),
  FOREIGN KEY (`guild_id`) REFERENCES `guilds` (`guild_id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_ranking_months` (
  `month` BIGINT PRIMARY KEY CHECK(month BETWEEN 190001 AND 999912),
  `observed_at` BIGINT NOT NULL CHECK(observed_at>0),
  `rule_version` LONGTEXT NOT NULL,
  `entries` LONGTEXT NOT NULL CHECK(json_valid(entries) AND LOWER(JSON_TYPE(entries))='array')
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_dungeon_reward_receipts` (
  `character_id` BIGINT NOT NULL CHECK(character_id BETWEEN 1 AND 65535),
  `account` LONGTEXT NOT NULL,
  `guild_id` BIGINT NOT NULL CHECK(guild_id>0),
  `instance_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(instance_id)=32),
  `event_id` LONGTEXT NOT NULL CHECK(CHAR_LENGTH(event_id)=32),
  `dungeon_id` BIGINT NOT NULL CHECK(dungeon_id>0),
  `reward_json` LONGTEXT NOT NULL CHECK(json_valid(reward_json) AND LOWER(JSON_TYPE(reward_json))='object'),
  `mail_id` BIGINT NOT NULL CHECK(mail_id>=0),
  PRIMARY KEY (`character_id`, `instance_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_dungeon_effective_progress` (
  `guild_id` BIGINT NOT NULL,
  `dungeon_id` BIGINT NOT NULL,
  `effective_clear_units` BIGINT NOT NULL CHECK(effective_clear_units BETWEEN 0 AND 4294967295),
  `decay_anchor_unix` BIGINT NOT NULL CHECK(decay_anchor_unix>0),
  PRIMARY KEY (`guild_id`, `dungeon_id`),
  FOREIGN KEY (`guild_id`, `dungeon_id`) REFERENCES `guild_dungeon_progress` (`guild_id`, `dungeon_id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_skin_storage` (
  `account` VARCHAR(160) PRIMARY KEY,
  `state_json` LONGTEXT NOT NULL DEFAULT '{"Owned":[]}' CHECK(json_valid(state_json) AND LOWER(JSON_TYPE(state_json))='object')
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_npc_common_benefits` (
  `guild_id` BIGINT NOT NULL,
  `effect` VARCHAR(160) NOT NULL,
  `benefit_id` BIGINT NOT NULL CHECK(benefit_id>0),
  `remaining` BIGINT NOT NULL CHECK(remaining BETWEEN 0 AND 32767),
  `deadline` BIGINT NOT NULL CHECK(deadline BETWEEN 1 AND 2147483647),
  PRIMARY KEY (`guild_id`, `effect`),
  FOREIGN KEY (`guild_id`) REFERENCES `guilds` (`guild_id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_guild_npc_benefits` (
  `character_id` BIGINT NOT NULL,
  `guild_id` BIGINT NOT NULL,
  `joined_at` BIGINT NOT NULL CHECK(joined_at>=0),
  `effect` LONGTEXT NOT NULL,
  `benefit_id` BIGINT NOT NULL CHECK(benefit_id>0),
  `remaining` BIGINT NOT NULL CHECK(remaining BETWEEN 0 AND 32767),
  `deadline` BIGINT NOT NULL CHECK(deadline BETWEEN 0 AND 2147483647),
  `selected` BIGINT NOT NULL DEFAULT 0 CHECK(selected IN(0,1)),
  PRIMARY KEY (`character_id`, `guild_id`, `joined_at`, `benefit_id`),
  FOREIGN KEY (`character_id`) REFERENCES `characters` (`id`) ON DELETE CASCADE,
  FOREIGN KEY (`guild_id`) REFERENCES `guilds` (`guild_id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_npc_training_receipts` (
  `request_id` VARCHAR(160) PRIMARY KEY,
  `selection` LONGTEXT NOT NULL CHECK(json_valid(selection) AND LOWER(JSON_TYPE(selection))='array'),
  FOREIGN KEY (`request_id`) REFERENCES `guild_npc_receipts` (`request_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_guild_npc_item_crafts` (
  `craft_id` VARCHAR(160) PRIMARY KEY CHECK(CHAR_LENGTH(craft_id)=64),
  `character_id` BIGINT NOT NULL,
  `guild_id` BIGINT NOT NULL,
  `joined_at` BIGINT NOT NULL CHECK(joined_at>=0),
  `npc_id` BIGINT NOT NULL CHECK(npc_id IN(400001065,400001061)),
  `benefit_id` BIGINT NOT NULL CHECK(benefit_id>0),
  `deadline` BIGINT NOT NULL CHECK(deadline BETWEEN 1 AND 2147483647),
  `item_core` LONGTEXT NOT NULL CHECK(json_valid(item_core)),
  `state` BIGINT NOT NULL DEFAULT 0 CHECK(state IN(0,1,2)),
  `mail_id` BIGINT NOT NULL DEFAULT 0 CHECK(mail_id>=0),
  CHECK((state=1 AND mail_id>0) OR (state IN(0,2) AND mail_id=0)),
  FOREIGN KEY (`character_id`) REFERENCES `characters` (`id`) ON DELETE CASCADE,
  `__u_guild_npc_item_craft_active_0` BIGINT GENERATED ALWAYS AS (IF(state=0, `character_id`, NULL)) VIRTUAL,
  `__u_guild_npc_item_craft_active_1` BIGINT GENERATED ALWAYS AS (IF(state=0, `npc_id`, NULL)) VIRTUAL,
  UNIQUE KEY `guild_npc_item_craft_active` (`__u_guild_npc_item_craft_active_0`, `__u_guild_npc_item_craft_active_1`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_beast_dungeon_reservations` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `instance_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(instance_id)=32),
  `attempt` BIGINT NOT NULL CHECK(attempt>0),
  `entry_epoch` BIGINT NOT NULL CHECK(entry_epoch>0),
  `day` BIGINT NOT NULL CHECK(day>0),
  `dungeon_id` BIGINT NOT NULL CHECK(dungeon_id BETWEEN 310 AND 314),
  `expected_used` BIGINT NOT NULL CHECK(expected_used BETWEEN 0 AND 1),
  `state` BIGINT NOT NULL CHECK(state BETWEEN 0 AND 2),
  PRIMARY KEY (`character_id`, `instance_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE,
  `__u_beast_pending_character_0` BIGINT GENERATED ALWAYS AS (IF(state=0, `character_id`, NULL)) VIRTUAL,
  UNIQUE KEY `beast_pending_character` (`__u_beast_pending_character_0`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_beast_stage_rewards` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `instance_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(instance_id)=32),
  `stage` BIGINT NOT NULL CHECK(stage BETWEEN 0 AND 5),
  `event_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(event_id)=32),
  `map_id` BIGINT NOT NULL,
  `monster_key` BIGINT NOT NULL CHECK(monster_key BETWEEN 1 AND 65535),
  `item_id` BIGINT NOT NULL,
  PRIMARY KEY (`character_id`, `instance_id`, `stage`),
  UNIQUE (`character_id`, `event_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_pvp_mission_facts` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `kind` BIGINT NOT NULL CHECK(1=1 AND kind IN(0,1)),
  `job` BIGINT NOT NULL CHECK(1=1 AND job BETWEEN 0 AND 15),
  `parameter` BIGINT NOT NULL CHECK(1=1 AND (kind=0 AND parameter BETWEEN 0 AND 11 OR kind=1 AND parameter BETWEEN 0 AND 2)),
  `instance_id` LONGTEXT NOT NULL CHECK(CHAR_LENGTH(instance_id)=32 AND instance_id NOT REGEXP BINARY '[^0-9a-f]' AND instance_id<>'00000000000000000000000000000000'),
  PRIMARY KEY (`character_id`, `kind`, `job`, `parameter`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_pvp_mission_rewards` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `mission_id` BIGINT NOT NULL CHECK(1=1 AND mission_id BETWEEN 1 AND 32767),
  `rewards_json` LONGTEXT NOT NULL CHECK(json_valid(rewards_json) AND LOWER(JSON_TYPE(rewards_json))='array'),
  PRIMARY KEY (`character_id`, `mission_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_pvp_daily_missions` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `service_day` BIGINT NOT NULL CHECK(1=1 AND service_day BETWEEN 1 AND 3652058),
  `state_json` LONGTEXT NOT NULL CHECK(json_valid(state_json) AND LOWER(JSON_TYPE(state_json))='object'),
  PRIMARY KEY (`character_id`, `service_day`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_ekern_cycle` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `service_day` BIGINT NOT NULL CHECK(service_day>=0),
  `normal_clears` BIGINT NOT NULL CHECK(normal_clears BETWEEN 0 AND 3),
  `trial_clears` BIGINT NOT NULL CHECK(trial_clears BETWEEN 0 AND 1),
  PRIMARY KEY (`character_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `cash_shop_promotion_rules` (
  `campaign` VARCHAR(96) NOT NULL,
  `period` VARCHAR(96) NOT NULL,
  `realm` VARCHAR(96) NOT NULL,
  `promotion_group` VARCHAR(96) NOT NULL,
  `rules_version` LONGTEXT NOT NULL,
  `rules_snapshot` LONGTEXT NOT NULL CHECK(json_valid(rules_snapshot)),
  `rule_kind` BIGINT NOT NULL DEFAULT 0 CHECK(rule_kind IN(0,1)),
  `carry_campaign` VARCHAR(96),
  `carry_period` VARCHAR(96),
  `carry_rules_version` VARCHAR(96),
  `carry_realm` VARCHAR(96),
  `carry_group` VARCHAR(96),
  `carry_rules_snapshot` LONGTEXT CHECK((rule_kind=0 AND carry_campaign IS NULL AND carry_period IS NULL AND carry_rules_version IS NULL AND carry_realm IS NULL AND carry_group IS NULL AND carry_rules_snapshot IS NULL) OR (rule_kind=1 AND carry_campaign IS NOT NULL AND carry_period IS NOT NULL AND carry_rules_version IS NOT NULL AND carry_realm IS NOT NULL AND carry_group IS NOT NULL AND carry_rules_snapshot IS NOT NULL AND json_valid(carry_rules_snapshot) AND carry_campaign=campaign AND carry_realm=realm AND carry_group=promotion_group AND carry_period<>period)),
  PRIMARY KEY (`campaign`, `period`, `realm`, `promotion_group`),
  KEY `__fk_ref_0` (`campaign`, `period`, `realm`, `promotion_group`),
  `__u_cash_shop_promotion_single_successor_0` VARCHAR(96) GENERATED ALWAYS AS (IF(rule_kind=1, `carry_campaign`, NULL)) VIRTUAL,
  `__u_cash_shop_promotion_single_successor_1` VARCHAR(96) GENERATED ALWAYS AS (IF(rule_kind=1, `carry_period`, NULL)) VIRTUAL,
  `__u_cash_shop_promotion_single_successor_2` VARCHAR(96) GENERATED ALWAYS AS (IF(rule_kind=1, `carry_rules_version`, NULL)) VIRTUAL,
  `__u_cash_shop_promotion_single_successor_3` VARCHAR(96) GENERATED ALWAYS AS (IF(rule_kind=1, `carry_realm`, NULL)) VIRTUAL,
  `__u_cash_shop_promotion_single_successor_4` VARCHAR(96) GENERATED ALWAYS AS (IF(rule_kind=1, `carry_group`, NULL)) VIRTUAL,
  UNIQUE KEY `cash_shop_promotion_single_successor` (`__u_cash_shop_promotion_single_successor_0`, `__u_cash_shop_promotion_single_successor_1`, `__u_cash_shop_promotion_single_successor_2`, `__u_cash_shop_promotion_single_successor_3`, `__u_cash_shop_promotion_single_successor_4`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `cash_shop_promotion_orders` (
  `order_id` VARCHAR(96) NOT NULL PRIMARY KEY CHECK(CHAR_LENGTH(order_id)=32),
  `account` LONGTEXT NOT NULL,
  `recipient_id` BIGINT NOT NULL CHECK(recipient_id BETWEEN 1 AND 65535),
  `campaign` VARCHAR(96) NOT NULL,
  `period` VARCHAR(96) NOT NULL,
  `realm` VARCHAR(96) NOT NULL,
  `promotion_group` VARCHAR(96) NOT NULL,
  `rules_version` LONGTEXT NOT NULL,
  `business_snapshot` LONGTEXT NOT NULL CHECK(json_valid(business_snapshot)),
  `count` BIGINT NOT NULL CHECK(count>=0),
  `revision` BIGINT NOT NULL CHECK(revision>0),
  `mail_ids` LONGTEXT NOT NULL CHECK(json_valid(mail_ids)),
  `committed_at` BIGINT NOT NULL CHECK(committed_at>=0),
  FOREIGN KEY (`campaign`, `period`, `realm`, `promotion_group`) REFERENCES `cash_shop_promotion_rules` (`campaign`, `period`, `realm`, `promotion_group`),
  KEY `__fk_ref_0` (`order_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `cash_shop_promotion_progress` (
  `account` VARCHAR(128) NOT NULL,
  `campaign` VARCHAR(96) NOT NULL,
  `period` VARCHAR(96) NOT NULL,
  `realm` VARCHAR(96) NOT NULL,
  `promotion_group` VARCHAR(96) NOT NULL,
  `count` BIGINT NOT NULL CHECK(count>=0),
  `revision` BIGINT NOT NULL CHECK(revision>=0),
  PRIMARY KEY (`account`, `campaign`, `period`, `realm`, `promotion_group`),
  FOREIGN KEY (`campaign`, `period`, `realm`, `promotion_group`) REFERENCES `cash_shop_promotion_rules` (`campaign`, `period`, `realm`, `promotion_group`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `cash_shop_promotion_awards` (
  `account` VARCHAR(96) NOT NULL,
  `campaign` VARCHAR(96) NOT NULL,
  `period` VARCHAR(96) NOT NULL,
  `realm` VARCHAR(96) NOT NULL,
  `promotion_group` VARCHAR(96) NOT NULL,
  `rules_version` VARCHAR(96) NOT NULL,
  `global_purchase` BIGINT NOT NULL CHECK(global_purchase>0),
  `order_id` VARCHAR(96) NOT NULL,
  `reward_snapshot` LONGTEXT NOT NULL CHECK(json_valid(reward_snapshot)),
  `mail_id` BIGINT NOT NULL CHECK(mail_id BETWEEN 1 AND 1073741823),
  PRIMARY KEY (`account`, `campaign`, `period`, `realm`, `promotion_group`, `rules_version`, `global_purchase`),
  FOREIGN KEY (`order_id`) REFERENCES `cash_shop_promotion_orders` (`order_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_rename_pending` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `source_uid` BIGINT NOT NULL CHECK(source_uid>=0),
  PRIMARY KEY (`character_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_chat_emoticons` (
  `account` VARCHAR(160) NOT NULL,
  `emoticon_id` BIGINT NOT NULL CHECK(emoticon_id BETWEEN 1 AND 32767),
  `macro` LONGBLOB NOT NULL CHECK(1=1 AND OCTET_LENGTH(macro)<=259),
  PRIMARY KEY (`account`, `emoticon_id`),
  FOREIGN KEY (`account`) REFERENCES `accounts` (`account_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_recent_emoticons` (
  `account` VARCHAR(160) PRIMARY KEY NOT NULL,
  `entries` LONGBLOB NOT NULL CHECK(1=1 AND OCTET_LENGTH(entries)=72),
  FOREIGN KEY (`account`) REFERENCES `accounts` (`account_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_prey_normal_progress` (
  `character_id` BIGINT PRIMARY KEY,
  `account` VARCHAR(160) NOT NULL,
  `day` BIGINT NOT NULL CHECK(1=1 AND day BETWEEN 10000101 AND 99991231),
  `branch` BIGINT NOT NULL CHECK(1=1 AND branch BETWEEN 1 AND 6),
  `progress` BIGINT NOT NULL CHECK(1=1 AND progress BETWEEN 0 AND 5),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_name_history` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `revision` BIGINT NOT NULL CHECK(revision>=0),
  `former_name` LONGTEXT NOT NULL,
  `changed_at` BIGINT NOT NULL CHECK(changed_at BETWEEN 0 AND 4294967295),
  PRIMARY KEY (`character_id`, `revision`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_anton_normal_progress` (
  `character_id` BIGINT PRIMARY KEY,
  `account` VARCHAR(160) NOT NULL,
  `day` BIGINT NOT NULL CHECK(1=1 AND day BETWEEN 10000101 AND 99991231),
  `branch` BIGINT NOT NULL CHECK(1=1 AND branch BETWEEN 1 AND 4),
  `progress` BIGINT NOT NULL CHECK(1=1 AND progress BETWEEN 0 AND 6),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `item_purchase_counts` (
  `account` VARCHAR(160) NOT NULL,
  `character_id` BIGINT NOT NULL CHECK(character_id BETWEEN 0 AND 65535),
  `item_id` BIGINT NOT NULL CHECK(item_id>0),
  `period` BIGINT NOT NULL CHECK(period BETWEEN 1 AND 4),
  `day` BIGINT NOT NULL CHECK((period=4 AND day=0) OR (period BETWEEN 1 AND 3 AND day BETWEEN 1 AND 3652058)),
  `count` BIGINT NOT NULL CHECK(count BETWEEN 1 AND 2147483647),
  PRIMARY KEY (`account`, `character_id`, `item_id`, `period`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_fiendwar_recovery` (
  `character_id` BIGINT NOT NULL,
  `instance_id` VARCHAR(160) NOT NULL,
  `owner_generation` BIGINT NOT NULL CHECK(owner_generation>0),
  `selection_epoch` BIGINT NOT NULL CHECK(selection_epoch>=0),
  `state` BIGINT NOT NULL CHECK(state IN(0,1,2)),
  `rejoin_until` BIGINT,
  `payment_json` LONGTEXT NOT NULL CHECK(json_valid(payment_json) AND LOWER(JSON_TYPE(payment_json))='object'),
  PRIMARY KEY (`character_id`, `instance_id`),
  CHECK((state=0 AND (rejoin_until IS NULL OR rejoin_until>=0)) OR (state IN(1,2) AND rejoin_until IS NOT NULL AND rejoin_until>=0)),
  FOREIGN KEY (`character_id`, `instance_id`) REFERENCES `character_raid_runs` (`character_id`, `instance_id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_fiendwar_title_facts` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `quest_id` BIGINT NOT NULL CHECK(quest_id BETWEEN 7003 AND 7008),
  `total` BIGINT NOT NULL CHECK(total BETWEEN 1 AND 65535),
  `applied` BIGINT NOT NULL DEFAULT 0 CHECK(applied>=0 AND applied<=total),
  PRIMARY KEY (`character_id`, `quest_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_dungeon_tournament_rewards` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `instance_id` VARCHAR(160) NOT NULL,
  `plan_json` LONGTEXT NOT NULL CHECK(json_valid(plan_json) AND LOWER(JSON_TYPE(plan_json))='object'),
  `first_choice` BIGINT NOT NULL CHECK(first_choice BETWEEN 0 AND 1),
  `second_choice` BIGINT NOT NULL CHECK(second_choice BETWEEN 0 AND 1),
  `rewards_json` LONGTEXT NOT NULL CHECK(json_valid(rewards_json) AND LOWER(JSON_TYPE(rewards_json))='array' AND JSON_LENGTH(rewards_json)=2),
  `mail_id` BIGINT,
  `revision` BIGINT NOT NULL CHECK(revision>=0),
  PRIMARY KEY (`character_id`, `instance_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`),
  FOREIGN KEY (`character_id`, `instance_id`) REFERENCES `character_dungeon_settlement_receipts` (`character_id`, `instance_id`),
  FOREIGN KEY (`mail_id`) REFERENCES `mailbox_messages` (`mail_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_material_balances` (
  `account` VARCHAR(160) NOT NULL,
  `item_id` BIGINT NOT NULL CHECK(item_id>0),
  `balance` BIGINT NOT NULL CHECK(balance BETWEEN 0 AND 2147483647),
  `raid_week` BIGINT NOT NULL CHECK(raid_week BETWEEN 0 AND 3652058),
  `raid_earned` BIGINT NOT NULL CHECK(raid_earned BETWEEN 0 AND 2147483647),
  `character_earned` LONGTEXT NOT NULL CHECK(json_valid(character_earned) AND LOWER(JSON_TYPE(character_earned))='object'),
  PRIMARY KEY (`account`, `item_id`),
  FOREIGN KEY (`account`) REFERENCES `account_wallets` (`account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_material_audit` (
  `audit_id` BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY,
  `account` LONGTEXT NOT NULL,
  `character_id` BIGINT NOT NULL CHECK(character_id BETWEEN 0 AND 65535),
  `generation` BIGINT NOT NULL CHECK(generation>=0),
  `action_name` LONGTEXT NOT NULL,
  `item_id` BIGINT NOT NULL CHECK(item_id>0),
  `before_state` LONGTEXT NOT NULL CHECK(json_valid(before_state) AND LOWER(JSON_TYPE(before_state))='object'),
  `after_state` LONGTEXT NOT NULL CHECK(json_valid(after_state) AND LOWER(JSON_TYPE(after_state))='object')
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_quest_notify` (
  `character_id` BIGINT PRIMARY KEY,
  `account` VARCHAR(160) NOT NULL,
  `entries` LONGBLOB NOT NULL CHECK(1=1 AND OCTET_LENGTH(entries)=16),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_privilege_service` (
  `character_id` BIGINT PRIMARY KEY,
  `started_at` BIGINT NOT NULL CHECK(started_at>0),
  `expires_at` BIGINT NOT NULL CHECK(expires_at>started_at AND expires_at<=4294967295),
  `purchase_season` BIGINT NOT NULL CHECK(purchase_season>=0),
  `reward_season` BIGINT NOT NULL CHECK(reward_season>=0),
  `last_login_day` BIGINT NOT NULL CHECK(last_login_day BETWEEN 1 AND 3652058),
  `login_days` BIGINT NOT NULL CHECK(login_days BETWEEN 1 AND last_login_day),
  `daily_claim_day` BIGINT NOT NULL CHECK(daily_claim_day BETWEEN 0 AND last_login_day),
  `claimed_milestones` BIGINT NOT NULL CHECK(claimed_milestones BETWEEN 0 AND 4294967295),
  FOREIGN KEY (`character_id`) REFERENCES `characters` (`id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_fiendwar_counter_stream` (
  `character_id` BIGINT PRIMARY KEY,
  `account` VARCHAR(160) NOT NULL,
  `stream` LONGTEXT NOT NULL CHECK(CHAR_LENGTH(stream) BETWEEN 1 AND 256),
  `sequence` BIGINT NOT NULL CHECK(sequence BETWEEN 1 AND 4294967295),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_strongway2019_rewards` (
  `account` VARCHAR(160) NOT NULL,
  `instance_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(instance_id)=32),
  `character_id` BIGINT NOT NULL CHECK(1=1 AND character_id BETWEEN 1 AND 65535),
  `task_attempt` BIGINT NOT NULL CHECK(1=1 AND task_attempt>0),
  `run_epoch` BIGINT NOT NULL CHECK(1=1 AND run_epoch>=0),
  `dungeon_id` BIGINT NOT NULL CHECK(1=1 AND dungeon_id IN(5359,5363,5360)),
  `bucket` BIGINT NOT NULL CHECK(1=1 AND bucket IN(0,1)),
  `day` BIGINT NOT NULL CHECK(1=1 AND day>0),
  `week` BIGINT NOT NULL CHECK(1=1 AND week>0),
  `created_at` BIGINT NOT NULL CHECK(1=1 AND created_at>=0),
  `reward_json` LONGTEXT NOT NULL CHECK(json_valid(reward_json) AND LOWER(JSON_TYPE(reward_json))='object'),
  `fact_json` LONGTEXT NOT NULL CHECK(json_valid(fact_json) AND LOWER(JSON_TYPE(fact_json))='object'),
  `mail_id` BIGINT NOT NULL CHECK(1=1 AND mail_id>=0),
  PRIMARY KEY (`account`, `instance_id`),
  UNIQUE (`account`, `bucket`, `day`),
  CHECK((bucket=0 AND dungeon_id IN(5359,5363)) OR (bucket=1 AND dungeon_id=5360))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_strongway2019_statistics` (
  `account` LONGTEXT NOT NULL,
  `character_id` BIGINT NOT NULL CHECK(1=1 AND character_id BETWEEN 1 AND 65535),
  `instance_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(instance_id)=32),
  `task_attempt` BIGINT NOT NULL CHECK(1=1 AND task_attempt>0),
  `run_epoch` BIGINT NOT NULL CHECK(1=1 AND run_epoch>=0),
  `dungeon_id` BIGINT NOT NULL CHECK(1=1 AND dungeon_id IN(5359,5363,5360)),
  `mode` BIGINT NOT NULL CHECK(1=1 AND mode IN(0,2,3)),
  `elapsed_ms` BIGINT CHECK(elapsed_ms IS NULL OR (1=1 AND elapsed_ms BETWEEN 0 AND 4294967295)),
  `fact_json` LONGTEXT NOT NULL CHECK(json_valid(fact_json) AND LOWER(JSON_TYPE(fact_json))='object'),
  PRIMARY KEY (`character_id`, `instance_id`),
  CHECK((dungeon_id=5359 AND mode=0 AND elapsed_ms IS NOT NULL) OR (dungeon_id=5363 AND mode=2 AND elapsed_ms IS NOT NULL) OR (dungeon_id=5360 AND mode=3))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_strongway2019_completions` (
  `account` VARCHAR(160) NOT NULL,
  `instance_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(instance_id)=32),
  `character_id` BIGINT NOT NULL CHECK(1=1 AND character_id BETWEEN 1 AND 65535),
  `task_attempt` BIGINT NOT NULL CHECK(1=1 AND task_attempt>0),
  `run_epoch` BIGINT NOT NULL CHECK(1=1 AND run_epoch>=0),
  `dungeon_id` BIGINT NOT NULL CHECK(1=1 AND dungeon_id IN(5359,5363,5360)),
  `bucket` BIGINT NOT NULL CHECK(1=1 AND bucket IN(0,1)),
  `day` BIGINT NOT NULL CHECK(1=1 AND day>0),
  `week` BIGINT NOT NULL CHECK(1=1 AND week>0),
  `created_at` BIGINT NOT NULL CHECK(1=1 AND created_at>=0),
  `reward_json` LONGTEXT NOT NULL CHECK(json_valid(reward_json) AND LOWER(JSON_TYPE(reward_json))='object'),
  `fact_json` LONGTEXT NOT NULL CHECK(json_valid(fact_json) AND LOWER(JSON_TYPE(fact_json))='object'),
  `state` BIGINT NOT NULL CHECK(1=1 AND state IN(0,1,2)),
  `mail_id` BIGINT CHECK(mail_id IS NULL OR (1=1 AND mail_id>=0)),
  PRIMARY KEY (`account`, `instance_id`),
  CHECK((state=1 AND mail_id IS NOT NULL) OR (state<>1 AND mail_id IS NULL)),
  CHECK((bucket=0 AND dungeon_id IN(5359,5363)) OR (bucket=1 AND dungeon_id=5360))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_strongway2019_match_facts` (
  `account` VARCHAR(160) NOT NULL,
  `character_id` BIGINT NOT NULL CHECK(1=1 AND character_id BETWEEN 1 AND 65535),
  `instance_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(instance_id)=32),
  `competition_id` LONGTEXT NOT NULL CHECK(CHAR_LENGTH(competition_id)=32),
  `bucket` BIGINT NOT NULL CHECK(bucket=1),
  `day` BIGINT NOT NULL CHECK(1=1 AND day>0),
  `week` BIGINT NOT NULL CHECK(1=1 AND week>0),
  `created_at` BIGINT NOT NULL CHECK(1=1 AND created_at>=0),
  `state` BIGINT NOT NULL CHECK(1=1 AND state IN(0,2)),
  `snapshot_json` LONGTEXT NOT NULL CHECK(json_valid(snapshot_json) AND LOWER(JSON_TYPE(snapshot_json))='object'),
  PRIMARY KEY (`account`, `instance_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_pcroom_claims` (
  `account` VARCHAR(160) PRIMARY KEY,
  `claim_day` BIGINT NOT NULL CHECK(1=1 AND claim_day>=0),
  FOREIGN KEY (`account`) REFERENCES `accounts` (`account_id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_pcroom_claims` (
  `character_id` BIGINT PRIMARY KEY,
  `account` VARCHAR(160) NOT NULL,
  `claim_day` BIGINT NOT NULL CHECK(1=1 AND claim_day>=0),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_fatigue_acceleration` (
  `character_id` BIGINT PRIMARY KEY,
  `account` VARCHAR(160) NOT NULL,
  `enabled` BIGINT NOT NULL CHECK(1=1 AND enabled IN(0,1)),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_battle_pass_seasons` (
  `account` VARCHAR(160) NOT NULL,
  `season_key` VARCHAR(160) NOT NULL CHECK(length(trim(season_key))>0),
  `total_experience` BIGINT NOT NULL DEFAULT 0 CHECK(1=1 AND total_experience>=0),
  `pass_type` BIGINT NOT NULL DEFAULT 0 CHECK(1=1 AND pass_type BETWEEN 0 AND 255),
  `revision` BIGINT NOT NULL DEFAULT 0 CHECK(1=1 AND revision>=0),
  PRIMARY KEY (`account`, `season_key`),
  KEY `__fk_ref_0` (`account`, `season_key`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_battle_pass_claims` (
  `account` VARCHAR(160) NOT NULL,
  `season_key` VARCHAR(160) NOT NULL,
  `level` BIGINT NOT NULL CHECK(1=1 AND level BETWEEN 1 AND 80),
  `track` BIGINT NOT NULL CHECK(1=1 AND track BETWEEN 0 AND 1),
  `recipient_character_id` BIGINT NOT NULL,
  PRIMARY KEY (`account`, `season_key`, `level`, `track`),
  FOREIGN KEY (`account`, `season_key`) REFERENCES `account_battle_pass_seasons` (`account`, `season_key`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `battle_pass_season_rules` (
  `season_key` VARCHAR(160) PRIMARY KEY NOT NULL CHECK(length(trim(season_key))>0),
  `start_utc` BIGINT NOT NULL CHECK(1=1 AND start_utc>=0),
  `end_utc` BIGINT NOT NULL CHECK(1=1 AND end_utc>start_utc),
  `rules_json` LONGTEXT NOT NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_battle_pass_mission_progress` (
  `account` VARCHAR(160) NOT NULL,
  `season_key` VARCHAR(160) NOT NULL,
  `category` BIGINT NOT NULL CHECK(1=1 AND category BETWEEN 0 AND 2),
  `period_key` BIGINT NOT NULL CHECK(1=1 AND period_key>=0),
  `mission_id` BIGINT NOT NULL CHECK(1=1 AND mission_id BETWEEN 1 AND 65535),
  `current_count` BIGINT NOT NULL CHECK(1=1 AND current_count>=0),
  PRIMARY KEY (`account`, `season_key`, `category`, `period_key`, `mission_id`),
  FOREIGN KEY (`account`, `season_key`) REFERENCES `account_battle_pass_seasons` (`account`, `season_key`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_battle_pass_mission_claims` (
  `account` VARCHAR(160) NOT NULL,
  `season_key` VARCHAR(160) NOT NULL,
  `category` BIGINT NOT NULL CHECK(1=1 AND category BETWEEN 0 AND 2),
  `period_key` BIGINT NOT NULL CHECK(1=1 AND period_key>=0),
  `mission_id` BIGINT NOT NULL CHECK(1=1 AND mission_id BETWEEN 1 AND 65535),
  `experience` BIGINT NOT NULL CHECK(1=1 AND experience>0),
  `claimed_at` BIGINT NOT NULL CHECK(1=1 AND claimed_at>=0),
  `resulting_season_revision` BIGINT NOT NULL CHECK(1=1 AND resulting_season_revision>0),
  PRIMARY KEY (`account`, `season_key`, `category`, `period_key`, `mission_id`),
  FOREIGN KEY (`account`, `season_key`) REFERENCES `account_battle_pass_seasons` (`account`, `season_key`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_battle_pass_source_events` (
  `account` VARCHAR(160) NOT NULL,
  `source_kind` VARCHAR(160) NOT NULL,
  `source_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(source_id)=32),
  `season_key` VARCHAR(160) NOT NULL,
  `occurred_at` BIGINT NOT NULL CHECK(1=1 AND occurred_at>=0),
  PRIMARY KEY (`account`, `source_kind`, `source_id`),
  FOREIGN KEY (`account`, `season_key`) REFERENCES `account_battle_pass_seasons` (`account`, `season_key`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_battle_pass_certificate_orders` (
  `account` VARCHAR(160) NOT NULL,
  `season_key` VARCHAR(160) NOT NULL,
  `order_id` VARCHAR(160) NOT NULL UNIQUE CHECK(CHAR_LENGTH(order_id)=32),
  `commodity_id` BIGINT NOT NULL CHECK(commodity_id=105659),
  `item_id` BIGINT NOT NULL CHECK(item_id=490705043),
  `cera` BIGINT NOT NULL CHECK(cera=4900),
  `recipient_character_id` BIGINT NOT NULL,
  `before_season_revision` BIGINT NOT NULL CHECK(1=1 AND before_season_revision>=0),
  `resulting_season_revision` BIGINT NOT NULL CHECK(1=1 AND resulting_season_revision>before_season_revision),
  `business_snapshot` LONGTEXT NOT NULL CHECK(json_valid(business_snapshot)),
  `committed_at` BIGINT NOT NULL CHECK(1=1 AND committed_at>=0),
  PRIMARY KEY (`account`, `season_key`),
  FOREIGN KEY (`account`, `season_key`) REFERENCES `account_battle_pass_seasons` (`account`, `season_key`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_battle_pass_cera_consumption` (
  `account` VARCHAR(160) NOT NULL,
  `season_key` VARCHAR(160) NOT NULL,
  `total_cera` BIGINT NOT NULL DEFAULT 0 CHECK(1=1 AND total_cera>=0),
  `numerator_remainder` BIGINT NOT NULL DEFAULT 0 CHECK(1=1 AND numerator_remainder BETWEEN 0 AND 99),
  PRIMARY KEY (`account`, `season_key`),
  FOREIGN KEY (`account`, `season_key`) REFERENCES `account_battle_pass_seasons` (`account`, `season_key`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_battle_pass_cera_orders` (
  `account` VARCHAR(160) NOT NULL,
  `season_key` VARCHAR(160) NOT NULL,
  `order_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(order_id)=32),
  `recipient_character_id` BIGINT NOT NULL,
  `cera` BIGINT NOT NULL CHECK(1=1 AND cera>0),
  `eligible_cera` BIGINT NOT NULL CHECK(1=1 AND eligible_cera BETWEEN 1 AND cera),
  `experience` BIGINT NOT NULL CHECK(1=1 AND experience>=0),
  `percentage` BIGINT NOT NULL CHECK(percentage BETWEEN 0 AND 65535),
  `before_remainder` BIGINT NOT NULL CHECK(before_remainder BETWEEN 0 AND 99),
  `resulting_remainder` BIGINT NOT NULL CHECK(resulting_remainder BETWEEN 0 AND 99),
  `before_season_revision` BIGINT NOT NULL CHECK(1=1 AND before_season_revision>=0),
  `resulting_season_revision` BIGINT NOT NULL CHECK(1=1 AND resulting_season_revision>before_season_revision),
  `business_snapshot` LONGTEXT NOT NULL CHECK(json_valid(business_snapshot)),
  `committed_at` BIGINT NOT NULL CHECK(1=1 AND committed_at>=0),
  PRIMARY KEY (`account`, `season_key`, `order_id`),
  FOREIGN KEY (`account`, `season_key`) REFERENCES `account_battle_pass_seasons` (`account`, `season_key`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_epic_wishes` (
  `character_id` BIGINT PRIMARY KEY,
  `account` VARCHAR(160) NOT NULL,
  `item_ids` LONGTEXT NOT NULL CHECK(json_valid(item_ids) AND LOWER(JSON_TYPE(item_ids))='array' AND JSON_LENGTH(item_ids)<=5),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_pcroom_timepoint_days` (
  `account` VARCHAR(160) NOT NULL,
  `day` BIGINT NOT NULL CHECK(day BETWEEN 10101 AND 99991231),
  `elapsed_ms` BIGINT NOT NULL CHECK(elapsed_ms>=0),
  `qualified` BIGINT NOT NULL CHECK(qualified IN(0,1)),
  PRIMARY KEY (`account`, `day`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_pcroom_timepoint_segments` (
  `account` VARCHAR(160) NOT NULL,
  `segment_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(segment_id)=32 AND segment_id NOT REGEXP BINARY '[^0-9a-f]'),
  `day` BIGINT NOT NULL CHECK(day BETWEEN 10101 AND 99991231),
  `total_ms` BIGINT NOT NULL CHECK(total_ms>=0),
  PRIMARY KEY (`account`, `segment_id`, `day`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_pcroom_timepoint_claims` (
  `account` VARCHAR(160) NOT NULL,
  `kind` BIGINT NOT NULL CHECK(kind IN(0,1)),
  `day` BIGINT NOT NULL CHECK((kind=0 AND day BETWEEN 10101 AND 99991231) OR (kind=1 AND day=0)),
  `reward_index` BIGINT NOT NULL CHECK(reward_index BETWEEN 0 AND 3),
  `recipient_id` BIGINT NOT NULL CHECK(recipient_id BETWEEN 1 AND 65535),
  `mail_id` BIGINT NOT NULL CHECK(mail_id>0),
  `item_id` BIGINT NOT NULL CHECK(item_id>0),
  `item_count` BIGINT NOT NULL CHECK(item_count>0),
  `claimed_at` BIGINT NOT NULL CHECK(claimed_at>=0),
  PRIMARY KEY (`account`, `kind`, `day`, `reward_index`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_fiendwar_guides` (
  `account` VARCHAR(160) NOT NULL,
  `slot` BIGINT NOT NULL CHECK(slot BETWEEN 0 AND 1),
  `week` BIGINT NOT NULL CHECK(week>0),
  `entry_epoch` BIGINT NOT NULL DEFAULT 0 CHECK(1=1 AND entry_epoch>=0),
  `character_id` BIGINT NOT NULL CHECK(character_id BETWEEN 1 AND 65535),
  PRIMARY KEY (`account`, `week`, `entry_epoch`, `slot`),
  UNIQUE (`account`, `week`, `entry_epoch`, `character_id`),
  FOREIGN KEY (`account`) REFERENCES `accounts` (`account_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_raid_quota_epochs` (
  `account` VARCHAR(160) NOT NULL,
  `raid_type` BIGINT NOT NULL CHECK(raid_type BETWEEN 0 AND 3),
  `entry_epoch` BIGINT NOT NULL DEFAULT 0 CHECK(1=1 AND entry_epoch>=0),
  `reward_epoch` BIGINT NOT NULL DEFAULT 0 CHECK(1=1 AND reward_epoch>=0),
  PRIMARY KEY (`account`, `raid_type`),
  FOREIGN KEY (`account`) REFERENCES `accounts` (`account_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_guild_npc_craft_weeks` (
  `character_id` BIGINT NOT NULL,
  `npc_id` BIGINT NOT NULL CHECK(npc_id=400001061),
  `week_start` BIGINT NOT NULL CHECK(week_start BETWEEN 1 AND 2147483647),
  `craft_id` LONGTEXT NOT NULL CHECK(CHAR_LENGTH(craft_id)=64),
  PRIMARY KEY (`character_id`, `npc_id`, `week_start`),
  FOREIGN KEY (`character_id`) REFERENCES `characters` (`id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `guild_dungeon_scroll_receipts` (
  `request_id` VARCHAR(160) PRIMARY KEY CHECK(CHAR_LENGTH(request_id)=64),
  `account` LONGTEXT NOT NULL,
  `character_id` BIGINT NOT NULL,
  `guild_id` BIGINT NOT NULL CHECK(guild_id>0),
  `joined_at_unix` BIGINT NOT NULL CHECK(joined_at_unix>=0),
  `source_uid` BIGINT NOT NULL CHECK(source_uid>0),
  `source_slot` BIGINT NOT NULL CHECK(source_slot>=0),
  `item_id` BIGINT NOT NULL CHECK(item_id>0),
  `dungeon_id` BIGINT NOT NULL CHECK(dungeon_id BETWEEN 1 AND 4294967295),
  `increment` BIGINT NOT NULL CHECK(increment>0),
  `before_clears` BIGINT NOT NULL CHECK(before_clears BETWEEN 0 AND 4294967295),
  `after_clears` BIGINT NOT NULL CHECK(after_clears BETWEEN 0 AND 4294967295),
  `before_units` BIGINT NOT NULL CHECK(before_units BETWEEN 0 AND 4294967295),
  `after_units` BIGINT NOT NULL CHECK(after_units BETWEEN 0 AND 4294967295),
  `created_at_unix` BIGINT NOT NULL CHECK(created_at_unix BETWEEN 1 AND 2147483647),
  CHECK(after_clears>=before_clears),
  CHECK(after_units>=before_units)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_endless_adventure_days` (
  `account` VARCHAR(160) NOT NULL,
  `day` BIGINT NOT NULL CHECK(day BETWEEN 0 AND 3652058),
  `earned` BIGINT NOT NULL CHECK(earned BETWEEN 0 AND 200),
  PRIMARY KEY (`account`, `day`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_daily_attendance_days` (
  `account` VARCHAR(160) NOT NULL,
  `day` BIGINT NOT NULL CHECK(day BETWEEN 10101 AND 99991231),
  `clears` BIGINT NOT NULL CHECK(clears BETWEEN 0 AND 2),
  PRIMARY KEY (`account`, `day`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_daily_attendance_claims` (
  `account` VARCHAR(160) NOT NULL,
  `kind` BIGINT NOT NULL CHECK(kind IN(0,1)),
  `reward_index` BIGINT NOT NULL CHECK((kind=0 AND reward_index BETWEEN 0 AND 27) OR (kind=1 AND reward_index BETWEEN 0 AND 2)),
  `day` BIGINT NOT NULL CHECK(day BETWEEN 10101 AND 99991231),
  `recipient_id` BIGINT NOT NULL CHECK(recipient_id BETWEEN 1 AND 65535),
  `mail_id` BIGINT NOT NULL CHECK(mail_id>0),
  `item_id` BIGINT NOT NULL CHECK(item_id>0),
  `item_count` BIGINT NOT NULL CHECK(item_count>0),
  `claimed_at` BIGINT NOT NULL CHECK(claimed_at>=0),
  PRIMARY KEY (`account`, `kind`, `reward_index`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `weekly_attendance_season` (
  `id` BIGINT PRIMARY KEY CHECK(id=1),
  `starts_at` BIGINT NOT NULL CHECK(starts_at>=0),
  `ends_at` BIGINT NOT NULL CHECK(ends_at>starts_at),
  `activated_at` BIGINT NOT NULL CHECK(activated_at>=starts_at AND activated_at<ends_at),
  `weeks` BIGINT NOT NULL CHECK(weeks BETWEEN 1 AND 20),
  CHECK(ends_at-starts_at=weeks*604800)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_weekly_attendance` (
  `account` VARCHAR(160) NOT NULL,
  `season_start` BIGINT NOT NULL CHECK(season_start>=0),
  `state` LONGTEXT NOT NULL CHECK(json_valid(state) AND LOWER(JSON_TYPE(state))='object'),
  PRIMARY KEY (`account`, `season_start`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_battle_pass_deluxe_orders` (
  `account` VARCHAR(160) NOT NULL,
  `season_key` VARCHAR(160) NOT NULL,
  `order_id` VARCHAR(160) NOT NULL UNIQUE CHECK(CHAR_LENGTH(order_id)=32),
  `commodity_id` BIGINT NOT NULL CHECK(commodity_id>0),
  `item_id` BIGINT NOT NULL CHECK(item_id=490705044),
  `cera` BIGINT NOT NULL CHECK(1=1 AND cera BETWEEN 1 AND 2147483647),
  `recipient_character_id` BIGINT NOT NULL,
  `before_season_revision` BIGINT NOT NULL CHECK(1=1 AND before_season_revision>=0),
  `resulting_season_revision` BIGINT NOT NULL CHECK(1=1 AND resulting_season_revision>before_season_revision),
  `before_total_experience` BIGINT NOT NULL CHECK(1=1 AND before_total_experience>=0),
  `paid_total_experience` BIGINT NOT NULL CHECK(1=1 AND paid_total_experience>=0),
  `resulting_total_experience` BIGINT NOT NULL CHECK(1=1 AND resulting_total_experience>=paid_total_experience),
  `business_snapshot` LONGTEXT NOT NULL CHECK(json_valid(business_snapshot)),
  `committed_at` BIGINT NOT NULL CHECK(1=1 AND committed_at>=0),
  PRIMARY KEY (`account`, `item_id`),
  FOREIGN KEY (`account`, `season_key`) REFERENCES `account_battle_pass_seasons` (`account`, `season_key`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_monster_mock_battle` (
  `account` VARCHAR(160) PRIMARY KEY,
  `revision` BIGINT NOT NULL CHECK(revision>0),
  `display_name` VARCHAR(160) NOT NULL,
  `lineup_stars` BIGINT NOT NULL CHECK(lineup_stars BETWEEN 0 AND 25),
  `state` LONGTEXT NOT NULL CHECK(json_valid(state) AND LOWER(JSON_TYPE(state))='object')
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_monster_mock_battle_runs` (
  `run_id` VARCHAR(160) PRIMARY KEY CHECK(CHAR_LENGTH(run_id)=32),
  `account` VARCHAR(160) NOT NULL,
  `character_id` BIGINT NOT NULL CHECK(character_id BETWEEN 1 AND 65535),
  `world_id` BIGINT NOT NULL CHECK(world_id>=0),
  `opened_at` BIGINT NOT NULL CHECK(opened_at>=0),
  `paid_revision` BIGINT NOT NULL CHECK(paid_revision>0),
  `state` BIGINT NOT NULL CHECK(state BETWEEN 0 AND 2),
  `__u_account_mock_battle_active_0` VARCHAR(160) GENERATED ALWAYS AS (IF(state=0, `account`, NULL)) VIRTUAL,
  UNIQUE KEY `account_mock_battle_active` (`__u_account_mock_battle_active_0`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_revised_beast_rewards` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `instance_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(instance_id)=32),
  `task_attempt` BIGINT NOT NULL CHECK(task_attempt>0),
  `epoch` BIGINT NOT NULL CHECK(epoch>0),
  `dungeon_id` BIGINT NOT NULL CHECK(dungeon_id BETWEEN 5335 AND 5339),
  `difficulty` BIGINT NOT NULL CHECK(difficulty BETWEEN 0 AND 2),
  `success` BIGINT NOT NULL CHECK(success IN (0,1)),
  `day_key` BIGINT NOT NULL,
  `week_key` BIGINT NOT NULL,
  `awarded` BIGINT NOT NULL CHECK(awarded IN (0,1)),
  `before_revision` BIGINT NOT NULL,
  `revision` BIGINT NOT NULL,
  `plan_snapshot` LONGTEXT NOT NULL CHECK(json_valid(plan_snapshot)),
  PRIMARY KEY (`character_id`, `instance_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_revised_beast_stage_rewards` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `instance_id` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(instance_id)=32),
  `task_attempt` BIGINT NOT NULL CHECK(task_attempt>0),
  `epoch` BIGINT NOT NULL CHECK(epoch>0),
  `dungeon_id` BIGINT NOT NULL CHECK(dungeon_id BETWEEN 5335 AND 5339),
  `difficulty` BIGINT NOT NULL CHECK(difficulty BETWEEN 0 AND 2),
  `success` BIGINT NOT NULL CHECK(success IN (0,1)),
  `day_key` BIGINT NOT NULL,
  `week_key` BIGINT NOT NULL,
  `awarded` BIGINT NOT NULL CHECK(awarded IN (0,1)),
  `before_revision` BIGINT NOT NULL,
  `revision` BIGINT NOT NULL,
  `plan_snapshot` LONGTEXT NOT NULL CHECK(json_valid(plan_snapshot)),
  PRIMARY KEY (`character_id`, `instance_id`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_npc_bookmarks` (
  `character_id` BIGINT PRIMARY KEY,
  `account` VARCHAR(160) NOT NULL,
  `entries` LONGBLOB NOT NULL CHECK(1=1 AND OCTET_LENGTH(entries)<=4096 AND OCTET_LENGTH(entries)%4=0),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_clear_reward_resets` (
  `character_id` BIGINT NOT NULL,
  `instance_id` VARCHAR(160) NOT NULL,
  PRIMARY KEY (`character_id`, `instance_id`),
  FOREIGN KEY (`character_id`, `instance_id`) REFERENCES `character_dungeon_card_rewards` (`character_id`, `instance_id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_dungeon_incount_extra` (
  `account` VARCHAR(160) NOT NULL,
  `dungeon` BIGINT NOT NULL CHECK(dungeon>0),
  `period` BIGINT NOT NULL,
  `extra` BIGINT NOT NULL CHECK(extra BETWEEN 0 AND 1000000),
  PRIMARY KEY (`account`, `dungeon`),
  FOREIGN KEY (`account`) REFERENCES `accounts` (`account_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_dungeon_reward_extra` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `kind` BIGINT NOT NULL CHECK(kind IN(0,1)),
  `target` BIGINT NOT NULL CHECK(target>0),
  `day` BIGINT NOT NULL,
  `daily_extra` BIGINT NOT NULL CHECK(daily_extra BETWEEN 0 AND 1000000),
  `week` BIGINT NOT NULL,
  `weekly_extra` BIGINT NOT NULL CHECK(weekly_extra BETWEEN 0 AND 1000000),
  PRIMARY KEY (`character_id`, `kind`, `target`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_single_dungeon_bindings` (
  `account` VARCHAR(160) NOT NULL,
  `group_id` BIGINT NOT NULL CHECK(group_id IN(1,3)),
  `period` BIGINT NOT NULL,
  `character_id` BIGINT NOT NULL CHECK(character_id BETWEEN 1 AND 65535),
  PRIMARY KEY (`account`, `group_id`, `character_id`),
  FOREIGN KEY (`account`) REFERENCES `accounts` (`account_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_various_buffs` (
  `character_id` BIGINT PRIMARY KEY,
  `account` VARCHAR(160) NOT NULL,
  `buffs` LONGTEXT NOT NULL CHECK(json_valid(buffs)),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_returning_mission_progress` (
  `account` VARCHAR(160) NOT NULL,
  `period_until` BIGINT NOT NULL CHECK(period_until BETWEEN 1 AND 4294967295),
  `mission_id` BIGINT NOT NULL CHECK(mission_id BETWEEN 1 AND 100),
  `progress` BIGINT NOT NULL CHECK(progress BETWEEN 0 AND 4294967295),
  PRIMARY KEY (`account`, `period_until`, `mission_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_returning_reward_claims` (
  `account` VARCHAR(160) NOT NULL,
  `period_until` BIGINT NOT NULL CHECK(period_until BETWEEN 1 AND 4294967295),
  `action` BIGINT NOT NULL CHECK(action IN (1,3,4)),
  `argument` BIGINT NOT NULL CHECK(argument BETWEEN 0 AND 100),
  `day` BIGINT NOT NULL,
  `recipient_id` BIGINT NOT NULL,
  `item_id` BIGINT NOT NULL CHECK(item_id>0),
  `item_count` BIGINT NOT NULL CHECK(item_count>0),
  `claimed_at` BIGINT NOT NULL,
  PRIMARY KEY (`account`, `period_until`, `action`, `argument`, `day`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_social_groups` (
  `account` VARCHAR(160) NOT NULL,
  `slot` BIGINT NOT NULL CHECK(slot BETWEEN 0 AND 3),
  `icon` BIGINT NOT NULL CHECK(icon BETWEEN 0 AND 7),
  `name` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(name) BETWEEN 1 AND 10),
  PRIMARY KEY (`account`, `slot`),
  UNIQUE (`account`, `name`),
  FOREIGN KEY (`account`) REFERENCES `accounts` (`account_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_hotkey_settings` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `profile` BIGINT NOT NULL CHECK(profile IN (0,1)),
  `hotkeys` LONGBLOB NOT NULL CHECK(1=1 AND OCTET_LENGTH(hotkeys) BETWEEN 1 AND 1399),
  PRIMARY KEY (`character_id`, `profile`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_fatigue_battery` (
  `character_id` BIGINT PRIMARY KEY,
  `charging` BIGINT NOT NULL CHECK(1=1 AND charging BETWEEN 0 AND 32767),
  `buff` BIGINT NOT NULL CHECK(1=1 AND buff BETWEEN 0 AND 65535),
  FOREIGN KEY (`character_id`) REFERENCES `character_fatigue` (`character_id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_social_presence` (
  `account` VARCHAR(160) PRIMARY KEY,
  `last_seen_unix` BIGINT NOT NULL CHECK(last_seen_unix>=0),
  FOREIGN KEY (`account`) REFERENCES `accounts` (`account_id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_seen_notices` (
  `account` VARCHAR(160) NOT NULL,
  `notice_id` BIGINT NOT NULL CHECK(notice_id BETWEEN 0 AND 127),
  PRIMARY KEY (`account`, `notice_id`),
  FOREIGN KEY (`account`) REFERENCES `accounts` (`account_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `auction_gold_deliveries` (
  `source_key` VARCHAR(160) PRIMARY KEY,
  `recipient_id` BIGINT NOT NULL,
  `recipient_account` VARCHAR(160) NOT NULL,
  `total_gold` BIGINT NOT NULL CHECK(total_gold BETWEEN 1 AND 2147483647),
  `claimed_gold` BIGINT NOT NULL DEFAULT 0 CHECK(claimed_gold>=0),
  `pending_gold` BIGINT NOT NULL CHECK(pending_gold BETWEEN 0 AND 2147483647),
  `remaining_gold` BIGINT NOT NULL CHECK(remaining_gold>=0),
  `voided_gold` BIGINT NOT NULL DEFAULT 0 CHECK(voided_gold>=0),
  `active_mail_id` BIGINT UNIQUE,
  `revision` BIGINT NOT NULL DEFAULT 0 CHECK(revision>=0),
  FOREIGN KEY (`recipient_id`, `recipient_account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE,
  CHECK(total_gold=claimed_gold+pending_gold+remaining_gold+voided_gold),
  CHECK((pending_gold>0 AND active_mail_id IS NOT NULL) OR (pending_gold=0 AND remaining_gold=0 AND active_mail_id IS NULL)),
  FOREIGN KEY (`active_mail_id`) REFERENCES `mailbox_messages` (`mail_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_strongway2019_event_claims` (
  `account` VARCHAR(160) NOT NULL,
  `spec_id` BIGINT NOT NULL CHECK(1=1 AND spec_id BETWEEN 0 AND 4),
  `period` BIGINT NOT NULL CHECK(1=1 AND period>=0),
  `character_id` BIGINT NOT NULL CHECK(character_id BETWEEN 1 AND 65535),
  `claimed_at` BIGINT NOT NULL CHECK(claimed_at>=0),
  `mail_id` BIGINT NOT NULL CHECK(mail_id>0),
  PRIMARY KEY (`account`, `spec_id`, `period`),
  CHECK((spec_id<2 AND period>0) OR (spec_id>=2 AND period=0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_tutorial_read_flags` (
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `flag_index` BIGINT NOT NULL CHECK(flag_index BETWEEN 0 AND 101),
  PRIMARY KEY (`character_id`, `flag_index`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_dungeon_best_clear_times` (
  `character_id` BIGINT NOT NULL CHECK(1=1 AND character_id BETWEEN 1 AND 65535),
  `account` VARCHAR(160) NOT NULL CHECK(1=1 AND CHAR_LENGTH(account)>0),
  `dungeon_id` BIGINT NOT NULL CHECK(1=1 AND dungeon_id BETWEEN 1 AND 4294967295),
  `difficulty` BIGINT NOT NULL CHECK(1=1 AND difficulty BETWEEN 0 AND 255),
  `best_clear_time_ms` BIGINT NOT NULL CHECK(1=1 AND best_clear_time_ms BETWEEN 0 AND 4294967295),
  `updated_instance_id` LONGTEXT NOT NULL CHECK(1=1 AND CHAR_LENGTH(updated_instance_id)=32 AND updated_instance_id NOT REGEXP BINARY '[^0-9a-f]'),
  `updated_is_new_record` BIGINT NOT NULL CHECK(1=1 AND updated_is_new_record IN(0,1)),
  PRIMARY KEY (`character_id`, `dungeon_id`, `difficulty`),
  FOREIGN KEY (`character_id`, `account`) REFERENCES `characters` (`id`, `account`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_dazzlement_tower_progress` (
  `character_id` BIGINT PRIMARY KEY,
  `account` LONGTEXT NOT NULL,
  `week` BIGINT NOT NULL CHECK(1=1 AND week BETWEEN 10000101 AND 99991231),
  `cleared_floors` BIGINT NOT NULL CHECK(1=1 AND cleared_floors>=0),
  `basic_reward_count` BIGINT NOT NULL CHECK(1=1 AND basic_reward_count>=0),
  `basic_reward_claimed` BIGINT NOT NULL CHECK(basic_reward_claimed IN(0,1)),
  `slots_json` LONGTEXT NOT NULL,
  `stash_json` LONGTEXT NOT NULL,
  FOREIGN KEY (`character_id`) REFERENCES `characters` (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `character_dazzlement_tower_clears` (
  `character_id` BIGINT NOT NULL,
  `instance_id` VARCHAR(160) NOT NULL,
  `account` LONGTEXT NOT NULL,
  `event_id` LONGTEXT NOT NULL,
  `task_attempt` BIGINT NOT NULL,
  `week` BIGINT NOT NULL CHECK(1=1 AND week BETWEEN 10000101 AND 99991231),
  `game_day` BIGINT NOT NULL CHECK(1=1 AND game_day>=0),
  `floor` BIGINT NOT NULL CHECK(1=1 AND floor>=1),
  `dungeon_id` BIGINT NOT NULL CHECK(1=1 AND dungeon_id>0),
  `basic_reward_count` BIGINT NOT NULL CHECK(1=1 AND basic_reward_count>=0),
  `unlocked_slot` BIGINT NOT NULL CHECK(1=1 AND unlocked_slot BETWEEN 0 AND 3),
  `drops_json` LONGTEXT NOT NULL,
  PRIMARY KEY (`character_id`, `instance_id`),
  FOREIGN KEY (`character_id`) REFERENCES `characters` (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `account_legacy_capsule_credits` (
  `source_namespace` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(source_namespace)>0),
  `source_sha256` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(source_sha256)=64 AND source_sha256 NOT REGEXP BINARY '[^0-9a-f]'),
  `source_account` VARCHAR(160) NOT NULL CHECK(CHAR_LENGTH(source_account)>0),
  `account` VARCHAR(160) NOT NULL,
  `source_experience` BIGINT NOT NULL CHECK(1=1 AND source_experience>=0),
  `scale` BIGINT NOT NULL CHECK(scale=10),
  `credited_experience` BIGINT NOT NULL CHECK(1=1 AND credited_experience>=0 AND credited_experience=source_experience*scale),
  `before_revision` BIGINT NOT NULL CHECK(before_revision>=0),
  `revision` BIGINT NOT NULL CHECK(revision=before_revision+1),
  `created_at` BIGINT NOT NULL CHECK(created_at>=0),
  PRIMARY KEY (`source_namespace`, `source_account`),
  UNIQUE (`source_sha256`, `account`),
  UNIQUE (`source_namespace`, `account`),
  FOREIGN KEY (`account`) REFERENCES `account_adventures` (`account`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `gm_login_history` (
  `id` BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY,
  `account` VARCHAR(160) NOT NULL,
  `client_ip` LONGTEXT NOT NULL,
  `channel_id` BIGINT NOT NULL DEFAULT 0,
  `succeeded` BIGINT NOT NULL DEFAULT 1,
  `failure_reason` LONGTEXT NOT NULL DEFAULT '',
  `created_at_utc` BIGINT NOT NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

CREATE TABLE IF NOT EXISTS `gm_dungeon_clear_history` (
  `id` BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY,
  `character_id` BIGINT NOT NULL,
  `account` VARCHAR(160) NOT NULL,
  `character_name` LONGTEXT NOT NULL,
  `dungeon_id` BIGINT NOT NULL,
  `map_id` BIGINT NOT NULL DEFAULT 0,
  `difficulty` BIGINT NOT NULL DEFAULT 0,
  `clear_time_ms` BIGINT NOT NULL DEFAULT 0,
  `fatigue_used` BIGINT NOT NULL DEFAULT 0,
  `is_party` BIGINT NOT NULL DEFAULT 0,
  `is_practice` BIGINT NOT NULL DEFAULT 0,
  `cleared_at_utc` BIGINT NOT NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;

-- === Standalone Indexes ===
CREATE UNIQUE INDEX `character_account_identity` ON `characters` (`id`, `account`);
CREATE INDEX `mailbox_inbox` ON `mailbox_messages` (`recipient_id`, `state`, `created_at`, `mail_id`);
CREATE INDEX `auction_listings_expiry` ON `auction_listings` (`state`, `expires_at_unix`);
CREATE INDEX `auction_listings_seller` ON `auction_listings` (`seller_character_id`, `state`);
CREATE INDEX `auction_listings_template` ON `auction_listings` (`state`, `item_template_id`, `listing_id`);
CREATE INDEX `character_weekly_dungeon_account` ON `character_weekly_dungeon` (`account`, `week`);
CREATE INDEX `guild_members_grade` ON `guild_members` (`guild_id`, `grade`);
CREATE INDEX `xiaoyue_account_day` ON `xiaoyue_activity_events` (`account`, `service_day`, `character_id`);
CREATE INDEX `xiaoyue_metric_day` ON `xiaoyue_activity_events` (`metric`, `service_day`, `account`, `character_id`);
CREATE INDEX `invite_inviter_clear` ON `invite_accounts` (`inviter`, `clear_at`);
CREATE INDEX `wp_clear_window` ON `woodpecker_clears` (`finished`);
CREATE INDEX `wp_clear_day` ON `woodpecker_clears` (`character_id`, `dungeon_id`, `finished`);
CREATE INDEX `wp_quota` ON `woodpecker_queries` (`character_id`, `queried`);
CREATE INDEX `wp_history_idx` ON `woodpecker_reports` (`reporter`, `created` DESC, `id` DESC);
CREATE INDEX `wp_by_status` ON `woodpecker_reports` (`status`, `created` DESC, `id` DESC);
CREATE INDEX `account_friend_recipient` ON `account_friend_pairs` (`recipient`, `sender`);
CREATE INDEX `united_friend_peer` ON `character_united_friends` (`peer_id`);
CREATE INDEX `dungeon_special_entry_day` ON `dungeon_special_entry_receipts` (`account`, `kind`, `service_day`, `character_id`);
CREATE INDEX `dungeon_altar_best` ON `dungeon_altar_clear_receipts` (`account`, `character_id`, `dungeon_id`, `completed_rounds` DESC, `play_milliseconds`);
CREATE INDEX `character_social_target` ON `character_social_links` (`target_id`, `kind`);
CREATE INDEX `character_raid_rewards_week` ON `character_raid_reward_receipts` (`character_id`, `week_key`, `final_phase`, `instance_id`);
CREATE INDEX `character_raid_clear_week` ON `character_raid_runs` (`character_id`, `raid_type`, `clear_week`);
CREATE INDEX `character_raid_rewards_type_week` ON `character_raid_reward_receipts` (`character_id`, `raid_type`, `week_key`, `final_phase`, `instance_id`);
CREATE INDEX `marriage_active_relation` ON `marriage_active_members` (`marriage_id`);
CREATE INDEX `marriage_first_history` ON `marriage_records` (`first_id`, `created_at` DESC, `marriage_id`);
CREATE INDEX `marriage_second_history` ON `marriage_records` (`second_id`, `created_at` DESC, `marriage_id`);
CREATE INDEX `guild_applications_character` ON `guild_applications` (`character_id`, `guild_id`);
CREATE INDEX `guild_cargo_history_recent` ON `guild_cargo_history` (`guild_id`, `id` DESC);
CREATE INDEX `guild_mileage_history_recent` ON `guild_mileage_history` (`guild_id`, `id` DESC);
CREATE INDEX `ix_guild_contribution_week` ON `guild_contribution_events` (`guild_id`, `character_id`, `joined_at_unix`, `week_start_unix`);
CREATE INDEX `ix_guild_contribution_daily_cap` ON `guild_contribution_events` (`character_id`, `business_day_unix`, `source`);
CREATE INDEX `guild_npc_due` ON `guild_npc_progress` (`upgrade_until`);
CREATE INDEX `guild_npc_crafts_due` ON `guild_npc_crafts` (`deadline`, `guild_id`);
CREATE INDEX `ix_pvp_rating_pending` ON `character_pvp_rating_claims` (`account`, `character_id`, `rating_mode`, `sequence`);
CREATE INDEX `ix_pvp_total_rating_pending` ON `account_pvp_total_rating_claims` (`account`, `sequence`);
CREATE INDEX `guild_hongbao_list` ON `guild_hongbao_records` (`guild_id`, `expires_at`, `record_id`);
CREATE INDEX `guild_hongbao_refund` ON `guild_hongbao_records` (`sender_account`, `refunded`, `expires_at`);
CREATE INDEX `guild_hongbao_daily` ON `guild_hongbao_claims` (`account`, `day_start_unix`);
CREATE INDEX `guild_ranking_party_period` ON `guild_ranking_party_clears` (`created_at`, `guild_id`);
CREATE INDEX `guild_dungeon_reward_instance` ON `guild_dungeon_reward_receipts` (`guild_id`, `instance_id`);
CREATE INDEX `guild_npc_item_craft_due` ON `character_guild_npc_item_crafts` (`deadline`);
CREATE INDEX `character_raid_account_admission` ON `character_raid_runs` (`account`, `raid_type`, `admitted_at`);
CREATE INDEX `character_raid_rewards_account_time` ON `character_raid_reward_receipts` (`account`, `created_at`);
CREATE INDEX `account_strongway2019_rewards_week` ON `account_strongway2019_rewards` (`account`, `bucket`, `week`);
CREATE INDEX `character_strongway2019_completions_pending` ON `character_strongway2019_completions` (`account`, `state`, `character_id`, `created_at`);
CREATE INDEX `character_strongway2019_match_facts_owner` ON `character_strongway2019_match_facts` (`account`, `character_id`, `created_at`);
CREATE INDEX `character_raid_entry_clear` ON `character_raid_runs` (`account`, `raid_type`, `entry_epoch`, `clear_week`);
CREATE INDEX `character_raid_reward_epoch` ON `character_raid_reward_receipts` (`account`, `raid_type`, `reward_epoch`, `week_key`, `final_phase`, `instance_id`);
CREATE INDEX `account_mock_battle_matching` ON `account_monster_mock_battle` (`lineup_stars`, `account`);
CREATE INDEX `account_mock_battle_name` ON `account_monster_mock_battle` (`display_name`);
CREATE INDEX `auction_gold_deliveries_recipient` ON `auction_gold_deliveries` (`recipient_id`, `recipient_account`);
CREATE INDEX `idx_gm_login_history_account` ON `gm_login_history` (`account`, `created_at_utc` DESC);
CREATE INDEX `idx_gm_login_history_time` ON `gm_login_history` (`created_at_utc` DESC);
CREATE INDEX `idx_gm_clear_history_time` ON `gm_dungeon_clear_history` (`cleared_at_utc` DESC);
CREATE INDEX `idx_gm_clear_history_account` ON `gm_dungeon_clear_history` (`account`, `cleared_at_utc` DESC);
CREATE INDEX `idx_gm_clear_history_char` ON `gm_dungeon_clear_history` (`character_id`, `cleared_at_utc` DESC);

-- === Triggers (RAISE -> SIGNAL, migration guard for side-effect triggers) ===
DELIMITER //
DROP TRIGGER IF EXISTS `title_book_exclusive_insert`//
CREATE TRIGGER `title_book_exclusive_insert` BEFORE INSERT ON `character_title_book_slots`
FOR EACH ROW
BEGIN
  IF (EXISTS(SELECT 1 FROM character_inventory_slots WHERE item_uid=NEW.item_uid) OR
     EXISTS(SELECT 1 FROM mailbox_attachments WHERE item_uid=NEW.item_uid)) THEN
    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'title item already has a position';
  END IF;
END//

DROP TRIGGER IF EXISTS `title_book_exclusive_update`//
CREATE TRIGGER `title_book_exclusive_update` BEFORE UPDATE ON `character_title_book_slots`
FOR EACH ROW
BEGIN
  IF (EXISTS(SELECT 1 FROM character_inventory_slots WHERE item_uid=NEW.item_uid) OR
     EXISTS(SELECT 1 FROM mailbox_attachments WHERE item_uid=NEW.item_uid)) THEN
    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'title item already has a position';
  END IF;
END//

DROP TRIGGER IF EXISTS `inventory_not_title_insert`//
CREATE TRIGGER `inventory_not_title_insert` BEFORE INSERT ON `character_inventory_slots`
FOR EACH ROW
BEGIN
  IF (EXISTS(SELECT 1 FROM character_title_book_slots WHERE item_uid=NEW.item_uid)) THEN
    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'item is in title book';
  END IF;
END//

DROP TRIGGER IF EXISTS `inventory_not_title_update`//
CREATE TRIGGER `inventory_not_title_update` BEFORE UPDATE ON `character_inventory_slots`
FOR EACH ROW
BEGIN
  IF (EXISTS(SELECT 1 FROM character_title_book_slots WHERE item_uid=NEW.item_uid)) THEN
    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'item is in title book';
  END IF;
END//

DROP TRIGGER IF EXISTS `mail_not_title_insert`//
CREATE TRIGGER `mail_not_title_insert` BEFORE INSERT ON `mailbox_attachments`
FOR EACH ROW
BEGIN
  IF (EXISTS(SELECT 1 FROM character_title_book_slots WHERE item_uid=NEW.item_uid)) THEN
    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'item is in title book';
  END IF;
END//

DROP TRIGGER IF EXISTS `mail_not_title_update`//
CREATE TRIGGER `mail_not_title_update` BEFORE UPDATE ON `mailbox_attachments`
FOR EACH ROW
BEGIN
  IF (EXISTS(SELECT 1 FROM character_title_book_slots WHERE item_uid=NEW.item_uid)) THEN
    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'item is in title book';
  END IF;
END//

DROP TRIGGER IF EXISTS `invite_capture_signup`//
CREATE TRIGGER `invite_capture_signup` AFTER INSERT ON `accounts`
FOR EACH ROW
BEGIN
  IF COALESCE(@dnf95_migrating, 0) = 0 THEN
    INSERT INTO invite_signups(account,registered_at) VALUES(NEW.account_id,UNIX_TIMESTAMP());
  END IF;
END//

DROP TRIGGER IF EXISTS `character_united_friend_cleanup`//
CREATE TRIGGER `character_united_friend_cleanup` AFTER DELETE ON `characters`
FOR EACH ROW
BEGIN
  DELETE FROM character_united_friends WHERE owner_id=OLD.id OR peer_id=OLD.id;
END//

DROP TRIGGER IF EXISTS `guild_cargo_exclusive_insert`//
CREATE TRIGGER `guild_cargo_exclusive_insert` BEFORE INSERT ON `guild_cargo_slots`
FOR EACH ROW
BEGIN
  IF (EXISTS(SELECT 1 FROM character_inventory_slots WHERE item_uid=NEW.item_uid) OR
     EXISTS(SELECT 1 FROM character_title_book_slots WHERE item_uid=NEW.item_uid) OR
     EXISTS(SELECT 1 FROM mailbox_attachments WHERE item_uid=NEW.item_uid)) THEN
    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'guild cargo item already has a position';
  END IF;
END//

DROP TRIGGER IF EXISTS `guild_cargo_exclusive_update`//
CREATE TRIGGER `guild_cargo_exclusive_update` BEFORE UPDATE ON `guild_cargo_slots`
FOR EACH ROW
BEGIN
  IF (EXISTS(SELECT 1 FROM character_inventory_slots WHERE item_uid=NEW.item_uid) OR
     EXISTS(SELECT 1 FROM character_title_book_slots WHERE item_uid=NEW.item_uid) OR
     EXISTS(SELECT 1 FROM mailbox_attachments WHERE item_uid=NEW.item_uid)) THEN
    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'guild cargo item already has a position';
  END IF;
END//

DROP TRIGGER IF EXISTS `inventory_not_guild_cargo_insert`//
CREATE TRIGGER `inventory_not_guild_cargo_insert` BEFORE INSERT ON `character_inventory_slots`
FOR EACH ROW
BEGIN
  IF (EXISTS(SELECT 1 FROM guild_cargo_slots WHERE item_uid=NEW.item_uid)) THEN
    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'item is in guild cargo';
  END IF;
END//

DROP TRIGGER IF EXISTS `inventory_not_guild_cargo_update`//
CREATE TRIGGER `inventory_not_guild_cargo_update` BEFORE UPDATE ON `character_inventory_slots`
FOR EACH ROW
BEGIN
  IF (EXISTS(SELECT 1 FROM guild_cargo_slots WHERE item_uid=NEW.item_uid)) THEN
    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'item is in guild cargo';
  END IF;
END//

DROP TRIGGER IF EXISTS `title_not_guild_cargo_insert`//
CREATE TRIGGER `title_not_guild_cargo_insert` BEFORE INSERT ON `character_title_book_slots`
FOR EACH ROW
BEGIN
  IF (EXISTS(SELECT 1 FROM guild_cargo_slots WHERE item_uid=NEW.item_uid)) THEN
    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'item is in guild cargo';
  END IF;
END//

DROP TRIGGER IF EXISTS `title_not_guild_cargo_update`//
CREATE TRIGGER `title_not_guild_cargo_update` BEFORE UPDATE ON `character_title_book_slots`
FOR EACH ROW
BEGIN
  IF (EXISTS(SELECT 1 FROM guild_cargo_slots WHERE item_uid=NEW.item_uid)) THEN
    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'item is in guild cargo';
  END IF;
END//

DROP TRIGGER IF EXISTS `mail_not_guild_cargo_insert`//
CREATE TRIGGER `mail_not_guild_cargo_insert` BEFORE INSERT ON `mailbox_attachments`
FOR EACH ROW
BEGIN
  IF (EXISTS(SELECT 1 FROM guild_cargo_slots WHERE item_uid=NEW.item_uid)) THEN
    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'item is in guild cargo';
  END IF;
END//

DROP TRIGGER IF EXISTS `mail_not_guild_cargo_update`//
CREATE TRIGGER `mail_not_guild_cargo_update` BEFORE UPDATE ON `mailbox_attachments`
FOR EACH ROW
BEGIN
  IF (EXISTS(SELECT 1 FROM guild_cargo_slots WHERE item_uid=NEW.item_uid)) THEN
    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'item is in guild cargo';
  END IF;
END//

DROP TRIGGER IF EXISTS `cash_shop_promotion_rules_immutable_update`//
CREATE TRIGGER `cash_shop_promotion_rules_immutable_update` BEFORE UPDATE ON `cash_shop_promotion_rules`
FOR EACH ROW
BEGIN
  SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'promotion rules are immutable';
END//

DROP TRIGGER IF EXISTS `cash_shop_promotion_rules_immutable_delete`//
CREATE TRIGGER `cash_shop_promotion_rules_immutable_delete` BEFORE DELETE ON `cash_shop_promotion_rules`
FOR EACH ROW
BEGIN
  SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'promotion rules are immutable';
END//

DROP TRIGGER IF EXISTS `cash_shop_promotion_valid_predecessor`//
CREATE TRIGGER `cash_shop_promotion_valid_predecessor` BEFORE INSERT ON `cash_shop_promotion_rules`
FOR EACH ROW
BEGIN
  IF (NEW.rule_kind=1) THEN
    IF (NOT EXISTS(SELECT 1 FROM cash_shop_promotion_rules
            WHERE campaign=NEW.carry_campaign AND period=NEW.carry_period AND rules_version=NEW.carry_rules_version
              AND realm=NEW.carry_realm AND promotion_group=NEW.carry_group AND rules_snapshot=NEW.carry_rules_snapshot AND rule_kind=0)) THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'promotion predecessor must be frozen and exact'; END IF;
  END IF;
END//

DROP TRIGGER IF EXISTS `inventory_version_character_inventory_items_insert`//
CREATE TRIGGER `inventory_version_character_inventory_items_insert` AFTER INSERT ON `character_inventory_items`
FOR EACH ROW
BEGIN
  IF COALESCE(@dnf95_migrating, 0) = 0 THEN
    UPDATE characters SET inventory_items_revision=inventory_items_revision+1 WHERE (id=NEW.character_id AND account=NEW.account);
    UPDATE account_cargo SET inventory_items_revision=inventory_items_revision+1 WHERE (NEW.character_id IS NULL AND account=NEW.account);
  END IF;
END//

DROP TRIGGER IF EXISTS `inventory_version_character_inventory_items_update`//
CREATE TRIGGER `inventory_version_character_inventory_items_update` AFTER UPDATE ON `character_inventory_items`
FOR EACH ROW
BEGIN
  IF COALESCE(@dnf95_migrating, 0) = 0 THEN
    UPDATE characters SET inventory_items_revision=inventory_items_revision+1 WHERE (id=OLD.character_id AND account=OLD.account) OR (id=NEW.character_id AND account=NEW.account);
    UPDATE account_cargo SET inventory_items_revision=inventory_items_revision+1 WHERE (OLD.character_id IS NULL AND account=OLD.account) OR (NEW.character_id IS NULL AND account=NEW.account);
  END IF;
END//

DROP TRIGGER IF EXISTS `inventory_version_character_inventory_items_delete`//
CREATE TRIGGER `inventory_version_character_inventory_items_delete` AFTER DELETE ON `character_inventory_items`
FOR EACH ROW
BEGIN
  IF COALESCE(@dnf95_migrating, 0) = 0 THEN
    UPDATE characters SET inventory_items_revision=inventory_items_revision+1 WHERE (id=OLD.character_id AND account=OLD.account);
    UPDATE account_cargo SET inventory_items_revision=inventory_items_revision+1 WHERE (OLD.character_id IS NULL AND account=OLD.account);
  END IF;
END//

DROP TRIGGER IF EXISTS `inventory_version_character_inventory_slots_insert`//
CREATE TRIGGER `inventory_version_character_inventory_slots_insert` AFTER INSERT ON `character_inventory_slots`
FOR EACH ROW
BEGIN
  IF COALESCE(@dnf95_migrating, 0) = 0 THEN
    UPDATE characters SET inventory_items_revision=inventory_items_revision+1 WHERE (id=NEW.character_id AND account=NEW.account);
    UPDATE account_cargo SET inventory_items_revision=inventory_items_revision+1 WHERE (NEW.character_id IS NULL AND account=NEW.account);
  END IF;
END//

DROP TRIGGER IF EXISTS `inventory_version_character_inventory_slots_update`//
CREATE TRIGGER `inventory_version_character_inventory_slots_update` AFTER UPDATE ON `character_inventory_slots`
FOR EACH ROW
BEGIN
  IF COALESCE(@dnf95_migrating, 0) = 0 THEN
    UPDATE characters SET inventory_items_revision=inventory_items_revision+1 WHERE (id=OLD.character_id AND account=OLD.account) OR (id=NEW.character_id AND account=NEW.account);
    UPDATE account_cargo SET inventory_items_revision=inventory_items_revision+1 WHERE (OLD.character_id IS NULL AND account=OLD.account) OR (NEW.character_id IS NULL AND account=NEW.account);
  END IF;
END//

DROP TRIGGER IF EXISTS `inventory_version_character_inventory_slots_delete`//
CREATE TRIGGER `inventory_version_character_inventory_slots_delete` AFTER DELETE ON `character_inventory_slots`
FOR EACH ROW
BEGIN
  IF COALESCE(@dnf95_migrating, 0) = 0 THEN
    UPDATE characters SET inventory_items_revision=inventory_items_revision+1 WHERE (id=OLD.character_id AND account=OLD.account);
    UPDATE account_cargo SET inventory_items_revision=inventory_items_revision+1 WHERE (OLD.character_id IS NULL AND account=OLD.account);
  END IF;
END//

DROP TRIGGER IF EXISTS `inventory_version_character_title_book_slots_insert`//
CREATE TRIGGER `inventory_version_character_title_book_slots_insert` AFTER INSERT ON `character_title_book_slots`
FOR EACH ROW
BEGIN
  IF COALESCE(@dnf95_migrating, 0) = 0 THEN
    UPDATE characters SET inventory_items_revision=inventory_items_revision+1 WHERE (id=NEW.character_id AND account=NEW.account);
    UPDATE account_cargo SET inventory_items_revision=inventory_items_revision+1 WHERE (NEW.character_id IS NULL AND account=NEW.account);
  END IF;
END//

DROP TRIGGER IF EXISTS `inventory_version_character_title_book_slots_update`//
CREATE TRIGGER `inventory_version_character_title_book_slots_update` AFTER UPDATE ON `character_title_book_slots`
FOR EACH ROW
BEGIN
  IF COALESCE(@dnf95_migrating, 0) = 0 THEN
    UPDATE characters SET inventory_items_revision=inventory_items_revision+1 WHERE (id=OLD.character_id AND account=OLD.account) OR (id=NEW.character_id AND account=NEW.account);
    UPDATE account_cargo SET inventory_items_revision=inventory_items_revision+1 WHERE (OLD.character_id IS NULL AND account=OLD.account) OR (NEW.character_id IS NULL AND account=NEW.account);
  END IF;
END//

DROP TRIGGER IF EXISTS `inventory_version_character_title_book_slots_delete`//
CREATE TRIGGER `inventory_version_character_title_book_slots_delete` AFTER DELETE ON `character_title_book_slots`
FOR EACH ROW
BEGIN
  IF COALESCE(@dnf95_migrating, 0) = 0 THEN
    UPDATE characters SET inventory_items_revision=inventory_items_revision+1 WHERE (id=OLD.character_id AND account=OLD.account);
    UPDATE account_cargo SET inventory_items_revision=inventory_items_revision+1 WHERE (OLD.character_id IS NULL AND account=OLD.account);
  END IF;
END//

DROP TRIGGER IF EXISTS `inventory_version_inventory_avatar_details_insert`//
CREATE TRIGGER `inventory_version_inventory_avatar_details_insert` AFTER INSERT ON `inventory_avatar_details`
FOR EACH ROW
BEGIN
  IF COALESCE(@dnf95_migrating, 0) = 0 THEN
    UPDATE characters SET inventory_items_revision=inventory_items_revision+1 WHERE (id,account) IN(SELECT character_id,account FROM character_inventory_items WHERE item_uid IN(NEW.item_uid));
    UPDATE account_cargo SET inventory_items_revision=inventory_items_revision+1 WHERE account IN(SELECT account FROM character_inventory_items WHERE character_id IS NULL AND item_uid IN(NEW.item_uid));
  END IF;
END//

DROP TRIGGER IF EXISTS `inventory_version_inventory_avatar_details_update`//
CREATE TRIGGER `inventory_version_inventory_avatar_details_update` AFTER UPDATE ON `inventory_avatar_details`
FOR EACH ROW
BEGIN
  IF COALESCE(@dnf95_migrating, 0) = 0 THEN
    UPDATE characters SET inventory_items_revision=inventory_items_revision+1 WHERE (id,account) IN(SELECT character_id,account FROM character_inventory_items WHERE item_uid IN(OLD.item_uid,NEW.item_uid));
    UPDATE account_cargo SET inventory_items_revision=inventory_items_revision+1 WHERE account IN(SELECT account FROM character_inventory_items WHERE character_id IS NULL AND item_uid IN(OLD.item_uid,NEW.item_uid));
  END IF;
END//

DROP TRIGGER IF EXISTS `inventory_version_inventory_avatar_details_delete`//
CREATE TRIGGER `inventory_version_inventory_avatar_details_delete` AFTER DELETE ON `inventory_avatar_details`
FOR EACH ROW
BEGIN
  IF COALESCE(@dnf95_migrating, 0) = 0 THEN
    UPDATE characters SET inventory_items_revision=inventory_items_revision+1 WHERE (id,account) IN(SELECT character_id,account FROM character_inventory_items WHERE item_uid IN(OLD.item_uid));
    UPDATE account_cargo SET inventory_items_revision=inventory_items_revision+1 WHERE account IN(SELECT account FROM character_inventory_items WHERE character_id IS NULL AND item_uid IN(OLD.item_uid));
  END IF;
END//

DROP TRIGGER IF EXISTS `inventory_version_inventory_creature_details_insert`//
CREATE TRIGGER `inventory_version_inventory_creature_details_insert` AFTER INSERT ON `inventory_creature_details`
FOR EACH ROW
BEGIN
  IF COALESCE(@dnf95_migrating, 0) = 0 THEN
    UPDATE characters SET inventory_items_revision=inventory_items_revision+1 WHERE (id,account) IN(SELECT character_id,account FROM character_inventory_items WHERE item_uid IN(NEW.item_uid));
    UPDATE account_cargo SET inventory_items_revision=inventory_items_revision+1 WHERE account IN(SELECT account FROM character_inventory_items WHERE character_id IS NULL AND item_uid IN(NEW.item_uid));
  END IF;
END//

DROP TRIGGER IF EXISTS `inventory_version_inventory_creature_details_update`//
CREATE TRIGGER `inventory_version_inventory_creature_details_update` AFTER UPDATE ON `inventory_creature_details`
FOR EACH ROW
BEGIN
  IF COALESCE(@dnf95_migrating, 0) = 0 THEN
    UPDATE characters SET inventory_items_revision=inventory_items_revision+1 WHERE (id,account) IN(SELECT character_id,account FROM character_inventory_items WHERE item_uid IN(OLD.item_uid,NEW.item_uid));
    UPDATE account_cargo SET inventory_items_revision=inventory_items_revision+1 WHERE account IN(SELECT account FROM character_inventory_items WHERE character_id IS NULL AND item_uid IN(OLD.item_uid,NEW.item_uid));
  END IF;
END//

DROP TRIGGER IF EXISTS `inventory_version_inventory_creature_details_delete`//
CREATE TRIGGER `inventory_version_inventory_creature_details_delete` AFTER DELETE ON `inventory_creature_details`
FOR EACH ROW
BEGIN
  IF COALESCE(@dnf95_migrating, 0) = 0 THEN
    UPDATE characters SET inventory_items_revision=inventory_items_revision+1 WHERE (id,account) IN(SELECT character_id,account FROM character_inventory_items WHERE item_uid IN(OLD.item_uid));
    UPDATE account_cargo SET inventory_items_revision=inventory_items_revision+1 WHERE account IN(SELECT account FROM character_inventory_items WHERE character_id IS NULL AND item_uid IN(OLD.item_uid));
  END IF;
END//

DROP TRIGGER IF EXISTS `inventory_version_mailbox_attachments_insert`//
CREATE TRIGGER `inventory_version_mailbox_attachments_insert` AFTER INSERT ON `mailbox_attachments`
FOR EACH ROW
BEGIN
  IF COALESCE(@dnf95_migrating, 0) = 0 THEN
    UPDATE characters SET inventory_items_revision=inventory_items_revision+1 WHERE (id,account) IN(SELECT character_id,account FROM character_inventory_items WHERE item_uid IN(NEW.item_uid));
    UPDATE account_cargo SET inventory_items_revision=inventory_items_revision+1 WHERE account IN(SELECT account FROM character_inventory_items WHERE character_id IS NULL AND item_uid IN(NEW.item_uid));
  END IF;
END//

DROP TRIGGER IF EXISTS `inventory_version_mailbox_attachments_update`//
CREATE TRIGGER `inventory_version_mailbox_attachments_update` AFTER UPDATE ON `mailbox_attachments`
FOR EACH ROW
BEGIN
  IF COALESCE(@dnf95_migrating, 0) = 0 THEN
    UPDATE characters SET inventory_items_revision=inventory_items_revision+1 WHERE (id,account) IN(SELECT character_id,account FROM character_inventory_items WHERE item_uid IN(OLD.item_uid,NEW.item_uid));
    UPDATE account_cargo SET inventory_items_revision=inventory_items_revision+1 WHERE account IN(SELECT account FROM character_inventory_items WHERE character_id IS NULL AND item_uid IN(OLD.item_uid,NEW.item_uid));
  END IF;
END//

DROP TRIGGER IF EXISTS `inventory_version_mailbox_attachments_delete`//
CREATE TRIGGER `inventory_version_mailbox_attachments_delete` AFTER DELETE ON `mailbox_attachments`
FOR EACH ROW
BEGIN
  IF COALESCE(@dnf95_migrating, 0) = 0 THEN
    UPDATE characters SET inventory_items_revision=inventory_items_revision+1 WHERE (id,account) IN(SELECT character_id,account FROM character_inventory_items WHERE item_uid IN(OLD.item_uid));
    UPDATE account_cargo SET inventory_items_revision=inventory_items_revision+1 WHERE account IN(SELECT account FROM character_inventory_items WHERE character_id IS NULL AND item_uid IN(OLD.item_uid));
  END IF;
END//

DROP TRIGGER IF EXISTS `legacy_capsule_credit_no_update`//
CREATE TRIGGER `legacy_capsule_credit_no_update` BEFORE UPDATE ON `account_legacy_capsule_credits`
FOR EACH ROW
BEGIN
  SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'legacy capsule credit is permanent';
END//

DROP TRIGGER IF EXISTS `legacy_capsule_credit_no_delete`//
CREATE TRIGGER `legacy_capsule_credit_no_delete` BEFORE DELETE ON `account_legacy_capsule_credits`
FOR EACH ROW
BEGIN
  SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'legacy capsule credit is permanent';
END//

DELIMITER ;
SET FOREIGN_KEY_CHECKS = 1;
