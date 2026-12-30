# Google Play: from a build to the store

Trace ID: N/A - native shell, DEC-438, ADR-0032

What the owner does by hand and what the repository does. The account is a personal one (owner, 2026-12-30, #11865). Rules of the store were read on its own pages on 2026-12-30; the sources are listed in that issue.

## 1. The upload key (once)

Google keeps the key that signs what people install. We hold only the **upload key**, which proves that a bundle comes from us. If it is lost, Google can reset it on request; if it leaks, ask for a reset the same day.

Run it on your own machine, outside the repository. It asks for a password:

```bash
keytool -genkeypair -keystore flowos-upload.p12 -storetype PKCS12 -alias upload -keyalg RSA -keysize 4096 -validity 10000 -dname "CN=FlowOS"
```

Keep the file and the password in the password manager. Neither goes to the repository, an issue or a chat.

## 2. The secrets of the build (once)

GitHub → Settings → Environments → new environment `google-play`. Limit it to the branch `main` and add yourself as the required reviewer, so nobody else starts a store build. Its secrets:

| Secret | Value |
|---|---|
| `ANDROID_UPLOAD_KEYSTORE_BASE64` | `base64 -w0 flowos-upload.p12` |
| `ANDROID_UPLOAD_KEY_ALIAS` | `upload` |
| `ANDROID_UPLOAD_KEYSTORE_PASSWORD` | the password of the file |
| `ANDROID_GOOGLE_SERVICES_BASE64` | `base64 -w0 google-services.json`, the Firebase file of `ua.in.flowos.app`; without it push is off |

## 3. A store build

Actions → «Android build» → Run workflow → branch `main`, tick `store`. The run gives `flowos-upload-key-<number>.aab`. The number is the version code: the store takes each one once and only upwards. The version people see is `ApplicationDisplayVersion` in `src/App/FlowOS.App/FlowOS.App.csproj`.

An ordinary run is signed with a throwaway key, and the store refuses its bundle.

## 4. The tests

1. **Internal testing** needs no finished listing. Upload the first bundle there and install it by the link on your own phone.
2. **Closed testing** needs the listing and every form of [`listing.md`](listing.md) filled in. At least **12 testers stay opted in for 14 days in a row**; a person who leaves and comes back starts again, so invite about 15.
3. **Production** opens after that: Dashboard → «Apply for production». The answers come from the test: who tested, what they said, what was changed. The review usually takes up to 7 days.

## 5. After the first upload

Links of the site open in the app only when the site names the key **Google** signs with, not the upload key. Copy the SHA-256 from Play Console → «App signing» and list it in `FirstPartyAuth:AndroidApps` of production, from which the site writes `/.well-known/assetlinks.json`. Never list a debug certificate there. The same print goes into the Firebase project if a service there asks for it.

