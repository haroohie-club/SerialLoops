# Contributor Guidelines for Serial Loops
Thank you very much for your interest in contributing to Serial Loops!

## Code of Conduct
Please make sure you read and understand the project's [code of conduct](/CODE_OF_CONDUCT.md).

## Style Guide
Our style guide is encoded in our repo's `.editorconfig` so ensure you're using your IDE's
style formatting to keep it in line with our repo's style. In general:
* Use target-typed `new()` and explicit types (avoid `var` except when the type is obvious)
* Use collection expressions (`[]`, `[.. items]`) rather than `new List<T>()` or `.ToList()` where the target type allows it
* Use file-scoped namespaces, and put `using` directives outside the namespace with `System` ones first
* Put opening braces on their own line and always use braces, even for single-line loops. Single-line ifs can be braceless.
* Name private fields `_camelCase`, private static fields, constants, properties, and methods `PascalCase`
* Check for null with `is null`/`is not null` rather than `==`/`!=`, and use `?.` and `??` where they simplify things
* Prefer string interpolation (`$"..."`) over concatenation; use `string.Format` for localized strings with placeholders
* Don't hardcode user-facing text: add it to `Strings.resx` and reference it through `Strings` (or the `localize` function in `SerialLoops.Lib`)
* In view models, use `[Reactive]` partial properties for simple bindable state, and `RaiseAndSetIfChanged` only when the setter needs custom logic

## Testing
Add tests for any new features you implement. Our tests run in a headless Avalonia project&mdash;put all tests here.

Please test on as many of our target platforms as you have access to before submitting your contribution.
If you can't test on all of them, we won't reject your contribution, but be upfront about any platform gaps in your PR.

Make sure you run the full test suite locally before contributing! Not all tests can be run in CI, so we especially
want to know if you made changes to sound-related stuff that everything works locally.

## AI Policy
The spirit of this project is intellectual curiosity and exploration, and therefore we don't recommend the use of AI.
If your PR is obviously vibe coded or you use AI to write your PR description, we will close it with prejudice.
