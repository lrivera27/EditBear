# EditBear

EditBear is an offline CLI for coding agents that edit C# and VB.NET. An agent can name the types to move, preview the changes, and apply them in one batch. EditBear verifies each file it writes.

## Change a family of methods

To change one code occurrence in each of eight methods, preview the selection, then apply it with the expected count. Here `$cli` points to the built EditBear DLL.

~~~powershell
dotnet $cli edit --details Client.cs --in 'Get*' --replace 25 100 --preview
dotnet $cli --summary edit Client.cs --in=8 'Get*' --replace 25 100 --apply
~~~

Use `--in GetOrders` for a single method. C# and VB.NET support the same patterns. For C# project-wide changes, `callers 'Api.Get*' --count` gives a total and `rename 'Api.Get*' 'Fetch*' --preview` checks a rename across declarations, interfaces and callers.
