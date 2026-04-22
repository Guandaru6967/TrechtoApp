const path = require("path");

module.exports = {
    entry: "../TrechtoStreamSDK.Client/Pages/MeetingSessionComponent.razor.js",
    output: {
        path: path.resolve(__dirname, "wwwroot/js"),
        filename: "mediasfu.bundle.js",
        library: "MediaSFUInterop",
        libraryTarget: "window"
    },
    mode: "production"
};