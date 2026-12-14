using Xunit;

// One CyberPDF instance per session: the app owns a single-instance mutex, so
// two end-to-end tests running at once would hand the second launch off to the
// first window instead of starting its own isolated profile.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
