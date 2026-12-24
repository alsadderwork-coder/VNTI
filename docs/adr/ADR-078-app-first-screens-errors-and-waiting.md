# ADR-078: The Android app's first screens, field errors, error page, waiting screen and opening

- Status: Accepted for implementation (Ahmad, 24 December 2026: the first screen as on the web, "sign in should not be
  there in the create application only send me code", "there is no loader same as UI in the mobile", "required field error
  is not shown under the fields there, nor error page", the splash screen "need more creative enhancement", then "do the
  changes i will test this tomorrow")
- Date: 24 December 2026
- Amends: ADR-054 (nationality first in the app), ADR-028 (no screenshots: not on an emulator with a test build)
- Keeps: ADR-051 (country-first profile), ADR-077 decisions 7 and 8 (waiting screen, errors that go), ADR-075

## Context

The app mixed nationality, sign-in and registration on one screen, showed problems in pop-up messages, showed nothing
when a request timed out, and let a traveller press again while a request ran. A signed-in traveller who opened the app
without a connection was sent to the sign-in screen.

## Decision

1. **The first screen asks only for the nationality.** Login and Create account stay disabled until it is chosen; "Another
   country" also needs the member country applied to. Nothing is preselected on a first use. The choice of the last
   successful sign-in is offered again.
2. **Login and Create account are separate screens.** Create account has one action, "Send me a code". The code has its own
   screen, which Login also opens for an address that was never confirmed.
3. **Every form uses one field element**: label, red star when required, input, error below. All problems are shown at once,
   the first is brought into view, and each goes when its field changes. The rules that need no screen are in
   `Vnti.Wallet.Core.Forms` and unit tested. The services check everything again.
4. **A page that cannot load becomes an error page** with the reason and Try again. An action that cannot reach the service
   shows the same page with "Back to the page", which returns the form with its values. The app does not repeat an action by
   itself: after a timeout the first try may have arrived. A refusal by the service stays a message on the form.
5. **The waiting screen follows the service calls, not the buttons.** An HTTP handler opens it, so questions the app asks
   between two calls stay visible. It is a native dialog window above the activity: it covers the tabs and takes presses and
   the Back key. Timing as on the web (150 ms, 600 ms, second text after 8 seconds). It does not appear during the passport
   chip reading or the face check, which have instructions of their own. Calls to other hosts by the wallet show it too.
6. **The opening continues the system splash screen.** Android allows only a still or a simple animated icon there, so the
   app draws the motion itself: the gold point goes round the orbit, the V is drawn, the name appears, and both move to
   where the first screen has them. It takes about 1.5 seconds, runs while the session is restored, and stands still when
   animations are off. It plays only on a cold start.
7. **Offline is not signed out.** Restoring the session fails with the error page when the service cannot be reached or
   answers with a server error. Only a refusal by the service ends the session.
8. **Test builds find the local stack before sign-in**: 10.0.2.2 on the emulator, localhost on a phone (`adb reverse` over
   the cable). The first screen of a test build can change it. Release builds contain neither the text nor the setting.
9. **CI walks the first screens on the emulator**, with pictures. For that a test build on an emulator allows screenshots;
   every phone and every release build still forbids them.

No package was added.

## Consequences

- The waiting screen exists on Android only. The iOS app is not delivered (O16); its fallback is the disabled button.
- The walk on the emulator showed that the app wrote country codes instead of names on Android: the build carries no culture
  data. Names now come from Android, in English like the rest of the app.
- The app cannot tell whether a request that timed out was carried out, and says so.
- The wallet provider and trust anchor addresses are now read at each call, so signing in with another country needs no
  restart.
