package com.husarp.linkpilot

import android.app.StatusBarManager
import android.app.role.RoleManager
import android.content.ClipData
import android.content.ClipboardManager
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.os.Build
import android.os.Bundle
import android.provider.Settings
import android.widget.Toast
import androidx.activity.ComponentActivity
import androidx.activity.compose.BackHandler
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts
import androidx.annotation.RequiresApi
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.selection.selectableGroup
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.ui.res.painterResource
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Add
import androidx.compose.material.icons.filled.Build
import androidx.compose.material.icons.filled.DateRange
import androidx.compose.material.icons.filled.Delete
import androidx.compose.material.icons.filled.Home
import androidx.compose.material.icons.automirrored.filled.List
import androidx.compose.material.icons.filled.Star
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.Card
import androidx.compose.material3.CardDefaults
import androidx.compose.material3.Checkbox
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.ListItem
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.RadioButton
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Shapes
import androidx.compose.material3.Surface
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.saveable.rememberSaveableStateHolder
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.unit.dp
import androidx.core.graphics.drawable.toBitmap
import androidx.core.view.WindowCompat
import androidx.compose.ui.graphics.ImageBitmap
import android.os.Handler
import android.os.Looper
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.Executors

// What the screens share: the settings, and a counter that goes up whenever something changed - on
// a screen, a tile, or by coming back to the app - so every screen shows what is true now.
//
// What is slow to find out - app names and icons, which browser is the default, the link log - is
// looked up away from the screen when the app starts (and again after a change) and kept here, so a
// tab only shows what is already known instead of asking Android while it is being drawn.
class Model(val app: Context) {
    val store = Store(app)
    var appearance by mutableStateOf(store.appearance); private set
    var tick by mutableIntStateOf(0)
    var askedForDefault = false   // the setup's step 3 sent you to Android's question

    var isDefault by mutableStateOf(Browsers.isDefault(app)); private set
    var currentDefault by mutableStateOf<String?>(null); private set   // the browser links go to instead, by name
    var log by mutableStateOf<List<LogEntry>?>(null); private set       // null: still being read
    private var installed by mutableStateOf<Set<Category>?>(null)   // null: not checked yet - taken as there
    fun isInstalled(c: Category) = installed?.contains(c) ?: true
    private val labels = ConcurrentHashMap<String, String>()
    private val icons = ConcurrentHashMap<String, ImageBitmap>()
    private val worker = Executors.newSingleThreadExecutor()
    private val main = Handler(Looper.getMainLooper())

    fun changed() { tick++; worker.execute { Tiles.refresh(app) }; reload() }

    fun changeAppearance(value: Appearance) {
        store.appearance = value
        appearance = value
    }

    fun reload() {
        worker.execute {
            val isDef = Browsers.isDefault(app)
            val other = if (isDef) null else Browsers.currentDefault(app)?.let { appLabel(it) }
            val cats = store.categories
            val there = cats.filter { Browsers.installed(app, it) }.toSet()
            cats.forEach { label(it) }
            val entries = store.readLog()
            main.post { isDefault = isDef; currentDefault = other; installed = there; log = entries }
        }
    }

    // Load app names only when the rule or preview picker needs them. Each visible row loads its icon.
    var ruleApps by mutableStateOf<List<Browsers.App>?>(null); private set
    private var readingApps = false
    fun loadRuleApps() {
        if (ruleApps != null || readingApps) return
        readingApps = true
        worker.execute {
            val work = Profiles.others(app).flatMap { Profiles.apps(app, it) }
                .map { Browsers.App(it.pkg, it.label + " (work)", it.profile) }
            val all = Browsers.apps(app) + work
            main.post { ruleApps = all; readingApps = false }
        }
    }

    private fun key(c: Category) = c.pkg + "|" + (c.profile ?: "")
    fun label(c: Category): String = labels.getOrPut("c:" + key(c)) { Browsers.label(app, c) }
    // An app by its key (Profiles.appKey) - one in the work profile is "Signal (work)", with the work badge.
    fun appLabel(key: String): String = labels.getOrPut(key) {
        val (pkg, profile) = Profiles.splitKey(key)
        val user = profile?.let { Profiles.user(app, it) }
        if (profile == null) Browsers.label(app, pkg) else (user?.let { Profiles.label(app, pkg, it) } ?: pkg) + " (work)"
    }
    fun icon(c: Category): ImageBitmap? =
        cachedIcon(c) ?: Browsers.icon(app, c)?.toBitmap(96, 96)?.asImageBitmap()?.also { icons[key(c)] = it }
    fun cachedIcon(c: Category): ImageBitmap? = icons[key(c)]
    fun cachedAppIcon(key: String): ImageBitmap? = icons["a:$key"]
    // an app's icon, for the link log - null for one that is gone
    fun appIcon(key: String): ImageBitmap? = cachedAppIcon(key) ?: try {
        val (pkg, profile) = Profiles.splitKey(key)
        val drawable = if (profile == null) app.packageManager.getApplicationIcon(pkg)
                       else Profiles.icon(app, pkg, Profiles.user(app, profile)!!)!!
        drawable.toBitmap(64, 64).asImageBitmap().also { icons["a:$key"] = it }
    } catch (_: Exception) { null }
}

class MainActivity : ComponentActivity() {
    private lateinit var model: Model
    private val askRole = registerForActivityResult(ActivityResultContracts.StartActivityForResult()) { model.changed() }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        model = Model(applicationContext)
        if (savedInstanceState == null) Updates.onAppStart(this)   // a fresh start - not a rotation or a return
        makeFirstCategory()   // what is slow to look up is read in onResume, which always follows
        setContent { App(model, ::makeDefault, ::openDefaultSettings, ::applySystemBars) }
    }

    private fun applySystemBars(dark: Boolean) {
        val bars = WindowCompat.getInsetsController(window, window.decorView)
        bars.isAppearanceLightStatusBars = !dark
        bars.isAppearanceLightNavigationBars = !dark
    }

    override fun onResume() {
        super.onResume()
        model.changed()
        Updates.onResume(this)   // carries on an update waiting on Android, then checks GitHub
    }

    override fun onPause() {
        super.onPause()
        Updates.onPause()
    }

    // With no category yet, the browser used until now becomes the first one - live - so links keep
    // going where they went.
    private fun makeFirstCategory() {
        val store = model.store
        val previous = Browsers.currentDefault(this)
        if (previous != null) store.originalBrowser = previous
        if (store.categories.isNotEmpty()) return
        val pkg = previous ?: Browsers.all(this).firstOrNull()?.pkg ?: return
        val name = Browsers.label(this, pkg)
        store.categories = listOf(Category(name, pkg))
        store.active = name
    }

    // Android asks the person to confirm - no app can make itself the default on its own.
    private fun makeDefault() {
        Browsers.currentDefault(this)?.let { model.store.originalBrowser = it }
        if (Build.VERSION.SDK_INT >= 29) {
            val roles = getSystemService(RoleManager::class.java)
            if (roles != null && roles.isRoleAvailable(RoleManager.ROLE_BROWSER) && !roles.isRoleHeld(RoleManager.ROLE_BROWSER)) {
                askRole.launch(roles.createRequestRoleIntent(RoleManager.ROLE_BROWSER))
                return
            }
        }
        openDefaultSettings()
    }

    private fun openDefaultSettings() {
        try { startActivity(Intent(Settings.ACTION_MANAGE_DEFAULT_APPS_SETTINGS)) }
        catch (_: Exception) { startActivity(Intent(Settings.ACTION_SETTINGS)) }
    }
}

// TrivioFlow design system 0.3.0, mapped to native Material components.
private val linkPilotLight = lightColorScheme(
    primary = Color(0xFF0369A1), onPrimary = Color.White,
    primaryContainer = Color(0xFFE8F1F7), onPrimaryContainer = Color(0xFF1A1D21),
    secondary = Color(0xFF4E5560), onSecondary = Color.White,
    secondaryContainer = Color(0xFFEEF0F2), onSecondaryContainer = Color(0xFF4E5560),
    tertiary = Color(0xFF276A37), onTertiary = Color.White,
    tertiaryContainer = Color(0xFFE3F3E6), onTertiaryContainer = Color(0xFF276A37),
    background = Color.White, onBackground = Color(0xFF1A1D21),
    surface = Color.White, onSurface = Color(0xFF1A1D21), onSurfaceVariant = Color(0xFF4E5560),
    surfaceVariant = Color(0xFFF4F4F5), surfaceContainer = Color(0xFFFAFAFA),
    surfaceContainerLow = Color.White, surfaceContainerHigh = Color(0xFFF4F4F5),
    surfaceContainerHighest = Color(0xFFECECEE), surfaceContainerLowest = Color.White,
    outline = Color(0xFF858B92), outlineVariant = Color(0xFFDEDFE0),
    error = Color(0xFFA1332F), onError = Color.White,
    errorContainer = Color(0xFFFBE7E6), onErrorContainer = Color(0xFFA1332F),
)

private val linkPilotDark = darkColorScheme(
    primary = Color(0xFF38BDF8), onPrimary = Color(0xFF082F49),
    primaryContainer = Color(0xFF21333D), onPrimaryContainer = Color(0xFFE6E8EA),
    secondary = Color(0xFFADB3BA), onSecondary = Color(0xFF141619),
    secondaryContainer = Color(0xFF23272C), onSecondaryContainer = Color(0xFFB3BAC1),
    tertiary = Color(0xFF8DD39C), onTertiary = Color(0xFF141619),
    tertiaryContainer = Color(0xFF19301F), onTertiaryContainer = Color(0xFF8DD39C),
    background = Color(0xFF141517), onBackground = Color(0xFFE6E8EA),
    surface = Color(0xFF141517), onSurface = Color(0xFFE6E8EA), onSurfaceVariant = Color(0xFFADB3BA),
    surfaceVariant = Color(0xFF1B1C1F), surfaceContainer = Color(0xFF101113),
    surfaceContainerLow = Color(0xFF18191C), surfaceContainerHigh = Color(0xFF1F2023),
    surfaceContainerHighest = Color(0xFF26272B), surfaceContainerLowest = Color(0xFF101113),
    outline = Color(0xFF6F7680), outlineVariant = Color(0xFF36373A),
    error = Color(0xFFF1A19C), onError = Color(0xFF141619),
    errorContainer = Color(0xFF3A1F1E), onErrorContainer = Color(0xFFF1A19C),
)

private val linkPilotShapes = Shapes(
    extraSmall = RoundedCornerShape(4.dp), small = RoundedCornerShape(6.dp),
    medium = RoundedCornerShape(8.dp), large = RoundedCornerShape(12.dp),
    extraLarge = RoundedCornerShape(12.dp),
)

private val destinations = listOf(
    "Profiles" to Icons.Default.Home,
    "Shortcuts" to Icons.Default.Star,
    "Rules" to Icons.AutoMirrored.Filled.List,
    "Cleaning" to Icons.Default.Build,
    "Activity" to Icons.Default.DateRange,
)

private enum class HeaderPage { App, Settings }

@Composable
fun App(m: Model, makeDefault: () -> Unit, openSettings: () -> Unit, applySystemBars: (Boolean) -> Unit) {
    val dark = m.appearance.usesDark(isSystemInDarkTheme())
    LaunchedEffect(dark) { applySystemBars(dark) }
    val colors = if (dark) linkPilotDark else linkPilotLight
    MaterialTheme(colorScheme = colors, shapes = linkPilotShapes) {
        var setup by rememberSaveable { mutableStateOf(!m.store.paused && !m.store.setupDone) }
        var tab by rememberSaveable { mutableIntStateOf(0) }
        var headerPage by rememberSaveable { mutableStateOf<HeaderPage?>(null) }
        var guideStart by rememberSaveable { mutableIntStateOf(1) }
        val pages = rememberSaveableStateHolder()
        BackHandler(enabled = headerPage != null && !setup) { headerPage = null }

        if (setup) Scaffold { pad ->
            Column(Modifier.padding(pad)) {
                val done = { m.store.setupDone = true; setup = false; m.changed() }
                SetupScreen(m, makeDefault, openSettings, guideStart, done) { i -> tab = i; done() }
            }
        } else Scaffold(
            topBar = { AppHeader(headerPage) { headerPage = it } },
            bottomBar = {
                AppNavigation(tab.takeIf { headerPage == null }) {
                    tab = it
                    headerPage = null
                }
            },
        ) { pad ->
            Column(Modifier.padding(pad)) {
                pages.SaveableStateProvider(headerPage?.name ?: tab) {
                    when (headerPage) {
                        HeaderPage.App -> LinkPilotAppInfo(
                            m,
                            showSetup = { headerPage = null; guideStart = 1; setup = true },
                            showGuide = { headerPage = null; guideStart = 5; setup = true },
                        )
                        HeaderPage.Settings -> LinkPilotSettings(m, makeDefault, openSettings)
                        null -> when (tab) {
                            0 -> HomeTab(m, makeDefault)
                            1 -> ShortcutsTab(m)
                            2 -> RulesTab(m)
                            3 -> CleaningTab(m)
                            else -> ActivityTab(m)
                        }
                    }
                }
            }
        }
    }
}

@Composable
private fun AppHeader(selected: HeaderPage?, select: (HeaderPage) -> Unit) {
    val colors = MaterialTheme.colorScheme
    Surface(color = colors.surfaceContainer) {
        Column(Modifier.statusBarsPadding()) {
            Row(
                Modifier.fillMaxWidth().heightIn(min = 60.dp).padding(horizontal = 16.dp),
                horizontalArrangement = Arrangement.spacedBy(8.dp),
                verticalAlignment = Alignment.CenterVertically,
            ) {
                Text(
                    selected?.name ?: "LinkPilot",
                    style = MaterialTheme.typography.titleLarge,
                    fontWeight = FontWeight.SemiBold,
                    modifier = Modifier.weight(1f),
                )
                Row(Modifier.selectableGroup(), horizontalArrangement = Arrangement.spacedBy(4.dp)) {
                    HeaderPage.entries.forEach { page ->
                        val active = page == selected
                        Box(
                            Modifier.widthIn(min = 48.dp).heightIn(min = 48.dp)
                                .selectable(active, onClick = { select(page) }, role = Role.Tab)
                                .padding(horizontal = 8.dp),
                            contentAlignment = Alignment.Center,
                        ) {
                            Text(
                                page.name,
                                color = if (active) colors.primary else colors.onSurfaceVariant,
                                style = MaterialTheme.typography.labelLarge,
                                modifier = Modifier.background(
                                    if (active) colors.primaryContainer else Color.Transparent,
                                    MaterialTheme.shapes.small,
                                ).padding(horizontal = 4.dp, vertical = 4.dp),
                            )
                        }
                    }
                }
            }
            HorizontalDivider()
        }
    }
}

@Composable
private fun AppNavigation(selected: Int?, select: (Int) -> Unit) {
    Surface(color = MaterialTheme.colorScheme.surfaceContainer) {
        Column(Modifier.navigationBarsPadding()) {
            HorizontalDivider()
            Row(
                Modifier.fillMaxWidth().selectableGroup().padding(horizontal = 4.dp),
                verticalAlignment = Alignment.Top,
            ) {
                destinations.forEachIndexed { index, (label, icon) ->
                    val isSelected = index == selected
                    NavigationDestination(label, icon, isSelected, Modifier.weight(1f)) { select(index) }
                }
            }
        }
    }
}

@Composable
private fun NavigationDestination(label: String, icon: ImageVector, selected: Boolean, modifier: Modifier, select: () -> Unit) {
    val colors = MaterialTheme.colorScheme
    val ink = if (selected) colors.primary else colors.onSurfaceVariant
    Column(
        modifier.heightIn(min = 60.dp).selectable(selected, onClick = select, role = Role.Tab)
            .padding(horizontal = 2.dp, vertical = 6.dp),
        horizontalAlignment = Alignment.CenterHorizontally,
        verticalArrangement = Arrangement.spacedBy(2.dp, Alignment.CenterVertically),
    ) {
        Box(
            Modifier.size(width = 40.dp, height = 28.dp).background(
                if (selected) colors.primaryContainer else Color.Transparent,
                MaterialTheme.shapes.small,
            ),
            contentAlignment = Alignment.Center,
        ) { Icon(icon, null, Modifier.size(19.dp), tint = ink) }
        Text(label, style = MaterialTheme.typography.labelSmall, color = ink, textAlign = TextAlign.Center)
    }
}
