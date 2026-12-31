# The release tests of WPF-NT.PdfViewer, run by test-release.sh: the engine's (core/). The control has no tests of its
# own; it has to build.
step build dotnet build src/WpfNt.PdfViewer -c Release -clp:ErrorsOnly
dotnet_test core core/tests/PdfViewer.Tests -c Release
