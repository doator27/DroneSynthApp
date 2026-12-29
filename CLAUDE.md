# Working on Drone Synth

- After every finished update, publish a new release: push, then run the Build workflow with the next version
  (`gh api -X POST repos/doator27/DroneSynthApp/actions/workflows/release.yml/dispatches -f ref=<branch> -f 'inputs[version]=0.4.0'`).
  It tests, builds and checks everything, and publishes only if all of it passes. New features raise the middle number, fixes the last.
- Never commit the Android signing key. It lives in the repository's secrets; replacing it would force everyone to reinstall.
- Colours come from `Theme`, never from fixed values, so that they follow the chosen theme (`Look.All`).
