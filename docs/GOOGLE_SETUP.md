# Setting up Google sign-in for Gamyncs

Gamyncs stores saves in each user's own Google Drive. For the "Sign in with Google"
popup to work, the app needs a **Google OAuth client ID**. You (the developer) create it once;
users never see any of this, they just click "Sign in with Google".

It's free. It takes about 10 minutes.

## 1. Create a Google Cloud project

1. Open <https://console.cloud.google.com/> and sign in.
2. Top bar → project picker → **New project**. Name it `Gamyncs` → **Create**.
3. Make sure the new project is selected in the top bar.

## 2. Turn on the Google Drive API

1. Menu → **APIs & Services** → **Library**.
2. Search **Google Drive API** → open it → **Enable**.

## 3. Set up the consent screen

1. Menu → **APIs & Services** → **OAuth consent screen** (may be called **Google Auth Platform → Branding**).
2. App name: `Gamyncs`. Support email: your email. Developer contact: your email.
3. Audience / user type: **External**.
4. Scopes (Data access): add
   - `.../auth/drive.file`: lets Gamyncs see **only the files it created**, never the rest of the user's Drive
   - `openid` and `.../auth/userinfo.email`: show which account is signed in
5. Save.

`drive.file` is a "non-sensitive" scope, so Google does not require a security review.

## 4. Create the client ID

1. Menu → **APIs & Services** → **Credentials** (or **Google Auth Platform → Clients**).
2. **Create credentials** → **OAuth client ID**.
3. Application type: **Desktop app**. Name: `Gamyncs desktop`.
4. **Create**, then **Download JSON**.

For desktop apps, Google does not treat the "client secret" as a real secret: it ships inside
the app and is safe to include. Gamyncs also uses PKCE, which protects the sign-in.

## 5. Put the client ID into Gamyncs

Pick one:

- **Built into the app (for releases):** open `src/Gamyncs/Services/GoogleDrive.cs` and replace
  `<GOOGLE_CLIENT_ID>` and `<GOOGLE_CLIENT_SECRET>` with the values from the JSON file.
- **Without rebuilding (for testing):** rename the downloaded file to `google-client.json` and
  put it next to `Gamyncs.exe`. It overrides the built-in values.
- **When building from source:** put `google-client.json` in `src/Gamyncs/`. The build copies it next
  to `Gamyncs.exe`, and `.gitignore` keeps it out of the repository.

## 6. Testing vs. published

While the consent screen's status is **Testing**:
- only Google accounts you add under **Test users** (Audience page) can sign in;
- sign-ins expire after 7 days, so users have to sign in again.

When it works, click **Publish app** on the Audience page to switch to **In production**.
Anyone can then sign in, and sign-ins stay valid. With only `drive.file` + basic profile scopes,
Google normally doesn't require verification. Users may see an "unverified app" notice until you
complete brand verification (optional, free).

## What Gamyncs stores in Drive

One folder named **Gamyncs** in the user's Drive, with one folder per game:

| File | What it is |
|---|---|
| `Gamyncs/library.json` | The list of games (names, exe names, save-folder templates) |
| `Gamyncs/{Game name}/saves.json` | The game's autosaves and manual saves list |
| `Gamyncs/{Game name}/Autosave 2026-11-27 18.30 (Gaming PC).zip` | One save (zipped save folder); manual saves start with `Manual save` |
| `Gamyncs/{Game name}/icon.png` | The game's icon |

The sign-in token is kept on each PC, encrypted with Windows DPAPI (only that Windows user can read it).
