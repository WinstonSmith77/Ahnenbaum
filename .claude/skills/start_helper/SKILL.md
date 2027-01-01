---
name: start_helper
description: Start Ahnenbaum like /start, but with razorHelper, which shows the unique name of the element under the mouse (such as Family:42) instead of the hover texts. Use when the user types /start_helper or asks to start the app with razorHelper or the element names.
---

Do all steps of `.claude/skills/start/SKILL.md`, with these differences:

- Step 1: the app has to run with `razorHelper`. If it runs without it (no `class="razor-helper"` in the page), do what is said there for the opposite case: restart it if it was started in this session, otherwise ask.
- Step 3: start it without the argument at the end, as the launch profile turns `razorHelper` on:

  `dotnet run --project src/Ahnenbaum.Web --launch-profile http -c Release`
- Step 5: also say that `razorHelper` is on.
