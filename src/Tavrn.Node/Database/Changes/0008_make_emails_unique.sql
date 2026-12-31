-- Until now, several accounts could confirm the same address. Only one of them can keep it.
UPDATE accounts SET email = NULL
WHERE EXISTS (
    SELECT 1 FROM accounts AS other
    WHERE other.email = accounts.email COLLATE NOCASE AND other.account_id < accounts.account_id);

-- Each address belongs to one account at most. Upper and lower case count as the same.
CREATE UNIQUE INDEX accounts_by_email ON accounts (email COLLATE NOCASE) WHERE email IS NOT NULL;
