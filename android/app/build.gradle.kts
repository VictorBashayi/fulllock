import java.net.URI
import java.security.MessageDigest
import java.util.Properties

plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.android")
    id("org.jetbrains.kotlin.plugin.compose")
}

// One version for the Windows receiver and the app: repo-root VERSION (e.g. 1.0.0)
val appVersion = rootProject.file("../VERSION").readText().trim()
val appVersionCode = appVersion.split(".").map { it.toInt() }.let { (major, minor, patch) -> major * 10000 + minor * 100 + patch }

// Release signing: FULLLOCK_* environment variables (CI) or android/keystore.properties (local, gitignored).
// Without them the release APK is built unsigned, so anyone can still build the project.
val keystoreProps = Properties().apply {
    val f = rootProject.file("keystore.properties")
    if (f.exists()) f.inputStream().use { load(it) }
}
fun signingValue(name: String): String? = System.getenv(name) ?: keystoreProps.getProperty(name)
val releaseKeystore = signingValue("FULLLOCK_KEYSTORE")

android {
    namespace = "com.f1controller"
    compileSdk = 35

    defaultConfig {
        applicationId = "io.github.victorbashayi.fulllock"
        minSdk = 26
        targetSdk = 35
        versionCode = appVersionCode
        versionName = appVersion
        ndk { abiFilters += listOf("arm64-v8a", "armeabi-v7a") }  // phones; vosk and jna are native
    }

    signingConfigs {
        if (releaseKeystore != null) {
            create("release") {
                storeFile = file(releaseKeystore)
                storePassword = signingValue("FULLLOCK_KEYSTORE_PASSWORD")
                keyAlias = signingValue("FULLLOCK_KEY_ALIAS")
                keyPassword = signingValue("FULLLOCK_KEY_PASSWORD")
            }
        }
    }

    buildTypes {
        release {
            if (releaseKeystore != null) signingConfig = signingConfigs.getByName("release")
            isMinifyEnabled = false
            proguardFiles(
                getDefaultProguardFile("proguard-android-optimize.txt"),
                "proguard-rules.pro"
            )
        }
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }

    kotlinOptions {
        jvmTarget = "17"
    }

    buildFeatures {
        compose = true
    }


    packaging {
        resources {
            excludes += "/META-INF/{AL2.0,LGPL2.1}"
        }
    }
}

// The speech model for the radio button (41 MB, Apache-2.0) is too big for the repo, so the first build fetches it
val fetchSpeechModel by tasks.registering {
    val name = "vosk-model-small-en-us-0.15"
    val sha256 = "30f26242c4eb449f948e42cb302dd7a686cb29a3423a8367f99ff41780942498"
    val model = file("src/main/assets/model-en-us")
    val uuid = File(model, "uuid")  // written last, so a half-unpacked model is fetched again
    onlyIf { !uuid.exists() }
    doLast {
        val zip = File(temporaryDir, "model.zip")
        val link = URI("https://alphacephei.com/vosk/models/$name.zip").toURL().openConnection()
        link.connectTimeout = 30_000
        link.readTimeout = 30_000
        link.getInputStream().use { from -> zip.outputStream().use { from.copyTo(it) } }
        val digest = MessageDigest.getInstance("SHA-256")
        zip.forEachBlock { bytes, n -> digest.update(bytes, 0, n) }
        val got = digest.digest().joinToString("") { "%02x".format(it) }
        if (got != sha256) throw GradleException("The speech model download isn't the expected file (SHA-256 $got)")
        copy {
            from(zipTree(zip)) { eachFile { path = path.removePrefix("$name/") }; includeEmptyDirs = false }
            into(model)
        }
        uuid.writeText("${name.removePrefix("vosk-model-")}\n")
        zip.delete()
    }
}
tasks.named("preBuild") { dependsOn(fetchSpeechModel) }

dependencies {
    val composeBom = platform("androidx.compose:compose-bom:2024.02.00")
    implementation(composeBom)

    implementation("androidx.core:core-ktx:1.12.0")
    implementation("androidx.lifecycle:lifecycle-runtime-ktx:2.7.0")
    implementation("androidx.activity:activity-compose:1.8.2")

    // Compose
    implementation("androidx.compose.ui:ui")
    implementation("androidx.compose.ui:ui-graphics")
    implementation("androidx.compose.ui:ui-tooling-preview")
    implementation("androidx.compose.material3:material3")
    implementation("androidx.compose.material:material-icons-extended")

    // Navigation
    implementation("androidx.navigation:navigation-compose:2.7.6")

    // DataStore for settings
    implementation("androidx.datastore:datastore-preferences:1.0.0")

    // Lifecycle
    implementation("androidx.lifecycle:lifecycle-viewmodel-compose:2.7.0")
    implementation("androidx.lifecycle:lifecycle-runtime-compose:2.7.0")

    // QR scanner for pairing (Apache-2.0; see assets/THIRD-PARTY-NOTICES.txt)
    implementation("com.journeyapps:zxing-android-embedded:4.3.0")

    // Offline speech recognition for the radio button (see assets/THIRD-PARTY-NOTICES.txt)
    implementation("com.alphacephei:vosk-android:0.3.75@aar")
    implementation("net.java.dev.jna:jna:5.18.1@aar")

    testImplementation("junit:junit:4.13.2")

    debugImplementation("androidx.compose.ui:ui-tooling")
    debugImplementation("androidx.compose.ui:ui-test-manifest")
}

// Release APK named FullLock-<version>.apk
androidComponents {
    onVariants(selector().withBuildType("release")) { variant ->
        variant.outputs.forEach { output ->
            (output as? com.android.build.api.variant.impl.VariantOutputImpl)?.outputFileName?.set("FullLock-$appVersion.apk")
        }
    }
}
