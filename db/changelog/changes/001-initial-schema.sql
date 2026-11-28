--liquibase formatted sql

--changeset globalcorp:001-customers
--comment: One row per username the first time any finance endpoint sees it.
CREATE TABLE customers (
    username   VARCHAR(64) NOT NULL,
    created_at TIMESTAMP(3) NOT NULL DEFAULT CURRENT_TIMESTAMP(3),
    PRIMARY KEY (username)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
--rollback DROP TABLE customers;

--changeset globalcorp:001-accounts
CREATE TABLE accounts (
    id            CHAR(36)      NOT NULL,
    username      VARCHAR(64)   NOT NULL,
    account_type  VARCHAR(16)   NOT NULL,
    name          VARCHAR(100)  NOT NULL,
    masked_number VARCHAR(16)   NOT NULL,
    balance       DECIMAL(15,2) NOT NULL,
    currency      CHAR(3)       NOT NULL DEFAULT 'USD',
    sort_order    INT           NOT NULL,
    PRIMARY KEY (id),
    KEY ix_accounts_username (username, sort_order),
    CONSTRAINT fk_accounts_customer FOREIGN KEY (username) REFERENCES customers (username),
    CONSTRAINT ck_accounts_type CHECK (account_type IN ('CHECKING', 'SAVINGS', 'CREDIT_CARD', 'BROKERAGE'))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
--rollback DROP TABLE accounts;

--changeset globalcorp:001-transactions
--comment: seq preserves insertion order for "newest first" within the same date.
CREATE TABLE transactions (
    seq         BIGINT        NOT NULL AUTO_INCREMENT,
    id          CHAR(36)      NOT NULL,
    account_id  CHAR(36)      NOT NULL,
    username    VARCHAR(64)   NOT NULL,
    tx_date     DATE          NOT NULL,
    description VARCHAR(200)  NOT NULL,
    category    VARCHAR(40)   NOT NULL,
    amount      DECIMAL(15,2) NOT NULL,
    PRIMARY KEY (seq),
    UNIQUE KEY ux_transactions_id (id),
    KEY ix_transactions_user_date (username, tx_date, seq),
    KEY ix_transactions_account_date (account_id, tx_date, seq),
    CONSTRAINT fk_transactions_account FOREIGN KEY (account_id) REFERENCES accounts (id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
--rollback DROP TABLE transactions;
