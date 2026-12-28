# Adds the home screen widget to the Xcode project that Unity made. Unity cannot make widgets itself.
#
# ruby tools/add_widget.rb iOS/Unity-iPhone.xcodeproj com.example.game 1.2.3 45
#   project, bundle ID of the app, version and build number (Apple wants the same two on the app and the widget)
require "xcodeproj"

path, bundle_id, version, build = ARGV
abort "Usage: add_widget.rb project bundle_id version build" if build.nil?
project = Xcodeproj::Project.open(path)
app = project.targets.find { |target| target.name == "Unity-iPhone" } or abort "The project has no target Unity-iPhone."
abort "The widget is already there." if project.targets.any? { |target| target.name == "NetWorthWidget" }

sources = File.expand_path("../app/ios", __dir__)
widget = project.new_target(:app_extension, "NetWorthWidget", :ios, "16.0", project.products_group, :swift)
widget.frameworks_build_phase.clear # Swift links what it imports by itself.
group = project.new_group("NetWorthWidget")
Dir[File.join(sources, "Widget", "*.swift")].sort.each { |file| widget.add_file_references([group.new_file(file)]) }
widget.build_configurations.each do |configuration|
  configuration.build_settings.merge!(
    "PRODUCT_NAME" => "NetWorthWidget",
    "PRODUCT_BUNDLE_IDENTIFIER" => bundle_id + ".widget",
    "INFOPLIST_FILE" => File.join(sources, "Widget", "Info.plist"),
    "GENERATE_INFOPLIST_FILE" => "NO",
    "MARKETING_VERSION" => version,
    "CURRENT_PROJECT_VERSION" => build,
    "IPHONEOS_DEPLOYMENT_TARGET" => "16.0",
    "SDKROOT" => "iphoneos",
    "SWIFT_VERSION" => "5.0",
    "SWIFT_OPTIMIZATION_LEVEL" => "-O",
    "SWIFT_COMPILATION_MODE" => "wholemodule",
    "TARGETED_DEVICE_FAMILY" => "1",
    "APPLICATION_EXTENSION_API_ONLY" => "YES",
    "SKIP_INSTALL" => "YES",
    "ARCHS" => "arm64",
    "LD_RUNPATH_SEARCH_PATHS" => ["$(inherited)", "@executable_path/Frameworks", "@executable_path/../../Frameworks"]
  )
end

# The app carries the widget inside it, and has two small Swift files: one tells the phone to draw it again, the other
# asks for the player's age where the law says so.
app.add_dependency(widget)
embed = app.new_copy_files_build_phase("Embed the widget")
embed.symbol_dst_subfolder_spec = :plug_ins
embed.add_file_reference(widget.product_reference, true).settings = { "ATTRIBUTES" => ["RemoveHeadersOnCopy"] }
%w[WidgetReload.swift AgeCheck.swift].each { |name| app.add_file_references([project.new_file(File.join(sources, name))]) }
app.build_configurations.each do |configuration|
  settings = configuration.build_settings
  settings["SWIFT_VERSION"] = "5.0"
  # The age check only exists since iOS 26, and older iPhones must still open the app.
  settings["OTHER_LDFLAGS"] = [settings["OTHER_LDFLAGS"] || "$(inherited)", "-weak_framework", "DeclaredAgeRange"].flatten
end
project.save
puts "The widget #{bundle_id}.widget is in the project, version #{version} (#{build})."
