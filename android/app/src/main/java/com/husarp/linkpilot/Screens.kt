package com.husarp.linkpilot

import android.app.StatusBarManager
import android.content.ClipData
import android.content.ClipboardManager
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.net.Uri
import android.os.Build
import android.provider.Settings
import android.widget.Toast
import androidx.annotation.RequiresApi
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.IntrinsicSize
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.LazyListScope
import androidx.compose.foundation.lazy.LazyListState
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Add
import androidx.compose.material.icons.filled.Delete
import androidx.compose.material.icons.filled.KeyboardArrowDown
import androidx.compose.material.icons.filled.KeyboardArrowUp
import androidx.compose.material.icons.outlined.Info
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.Card
import androidx.compose.material3.CardDefaults
import androidx.compose.material3.Checkbox
import androidx.compose.material3.FilterChip
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.ListItem
import androidx.compose.material3.ListItemDefaults
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.offset
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.RadioButton
import androidx.compose.material3.Surface
import androidx.compose.material3.Switch
import androidx.compose.material3.Tab
import androidx.compose.material3.TabRow
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.saveable.rememberSaveableStateHolder
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.drawWithContent
import androidx.compose.ui.graphics.BlendMode
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.CompositingStrategy
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.text.SpanStyle
import androidx.compose.ui.text.buildAnnotatedString
import androidx.compose.ui.text.withStyle
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.text.TextRange
import androidx.compose.ui.text.input.TextFieldValue
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.core.graphics.drawable.toBitmap
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

// The five tabs - Home, Shortcuts, Rules, Cleaning, Log. Every section is a card with a big title and
// one short line; the longer explanation sits behind its (i) button, as the "?" marks do on Windows.

// ---- building blocks -------------------------------------------------------------------------------

@Composable
fun PageTitle(text: String, line: String? = null) {
    Column(Modifier.padding(bottom = 4.dp)) {
        Text(text, style = MaterialTheme.typography.headlineMedium, fontWeight = FontWeight.Bold)
        if (line != null) Text(line, style = MaterialTheme.typography.bodyLarge, color = MaterialTheme.colorScheme.onSurfaceVariant)
    }
}

// A section: big title - with the (i) right beside it where there is more to say - one line under
// it, then what is in it.
@Composable
fun SectionCard(title: String, line: String? = null, info: List<String>? = null, content: @Composable ColumnScope.() -> Unit) {
    var open by rememberSaveable(title) { mutableStateOf(false) }
    Card(Modifier.fillMaxWidth(), colors = CardDefaults.cardColors(containerColor = MaterialTheme.colorScheme.surfaceContainerLow),
         border = BorderStroke(1.dp, MaterialTheme.colorScheme.outlineVariant)) {
        Column(Modifier.padding(16.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
            Column {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Text(title, style = MaterialTheme.typography.titleLarge, fontWeight = FontWeight.SemiBold, modifier = Modifier.weight(1f, fill = false))
                    if (info != null) IconButton(onClick = { open = !open }) {
                        Icon(Icons.Outlined.Info, if (open) "Hide details" else "Show details", tint = MaterialTheme.colorScheme.primary)
                    }
                }
                if (line != null) Text(line, style = MaterialTheme.typography.bodyMedium, color = MaterialTheme.colorScheme.onSurfaceVariant)
            }
            if (open && info != null) InfoBox(info)
            content()
        }
    }
}

// The longer explanation: one point per line, its first words ("Offline:") in bold.
@Composable
fun InfoBox(points: List<String>) {
    Column(Modifier.fillMaxWidth().background(MaterialTheme.colorScheme.secondaryContainer, MaterialTheme.shapes.medium).padding(12.dp),
           verticalArrangement = Arrangement.spacedBy(8.dp)) {
        points.forEach { point ->
            val colon = point.indexOf(": ")
            Row {
                Text("•", color = MaterialTheme.colorScheme.onSecondaryContainer, modifier = Modifier.width(14.dp))
                Text(buildAnnotatedString {
                    if (colon in 1..30) {
                        withStyle(SpanStyle(fontWeight = FontWeight.Bold)) { append(point.substring(0, colon + 1)) }
                        append(point.substring(colon + 1))
                    } else append(point)
                }, style = MaterialTheme.typography.bodyMedium, color = MaterialTheme.colorScheme.onSecondaryContainer)
            }
        }
    }
}

@Composable
fun SwitchRow(title: String, text: String, on: Boolean, change: (Boolean) -> Unit) {
    Row(Modifier.fillMaxWidth().heightIn(min = 48.dp).toggleable(value = on, role = Role.Switch, onValueChange = change)
        .padding(vertical = 4.dp), verticalAlignment = Alignment.CenterVertically) {
        Column(Modifier.weight(1f)) {
            Text(title, style = MaterialTheme.typography.titleMedium)
            Text(text, style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
        }
        Spacer(Modifier.width(12.dp))
        Switch(checked = on, onCheckedChange = null)
    }
}

// Steps to take, one per line, each with its number in a circle.
@Composable
fun NumberedSteps(steps: List<String>) {
    Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
        steps.forEachIndexed { i, step ->
            Row(verticalAlignment = Alignment.CenterVertically) {
                Box(Modifier.size(30.dp).background(MaterialTheme.colorScheme.primary, CircleShape), contentAlignment = Alignment.Center) {
                    Text("${i + 1}", color = MaterialTheme.colorScheme.onPrimary, fontWeight = FontWeight.Bold)
                }
                Spacer(Modifier.width(12.dp))
                Text(step, style = MaterialTheme.typography.bodyLarge)
            }
        }
    }
}

@Composable
fun AppIcon(pkg: String) {
    val ctx = LocalContext.current
    val picture = remember(pkg) {
        try { ctx.packageManager.getApplicationIcon(pkg).toBitmap(96, 96).asImageBitmap() } catch (_: Exception) { null }
    }
    if (picture != null) Image(picture, null, Modifier.size(36.dp)) else Spacer(Modifier.size(36.dp))
}

// A small icon in front of a name, in a line of text - nothing if there is none.
@Composable
private fun visibleAppIcon(m: Model, key: String): ImageBitmap? {
    val icon by produceState(m.cachedAppIcon(key), m, key) {
        value = m.cachedAppIcon(key)
        if (key.isNotEmpty() && value == null) value = withContext(Dispatchers.IO) { m.appIcon(key) }
    }
    return icon
}

@Composable
internal fun visibleCategoryIcon(m: Model, category: Category?): ImageBitmap? {
    val icon by produceState(category?.let(m::cachedIcon), m, category) {
        value = category?.let(m::cachedIcon)
        if (category != null && value == null) value = withContext(Dispatchers.IO) { m.icon(category) }
    }
    return icon
}

@Composable
fun SmallIcon(picture: androidx.compose.ui.graphics.ImageBitmap?) {
    if (picture != null) Image(picture, null, Modifier.size(20.dp))
    else Spacer(Modifier.size(20.dp))
    Spacer(Modifier.width(6.dp))
}

// A category's browser icon - with the work badge if it is in the work profile. Kept by the Model.
@Composable
fun CategoryIcon(m: Model, c: Category, size: Dp = 36.dp) {
    val picture = visibleCategoryIcon(m, c)
    if (picture != null) Image(picture, null, Modifier.size(size)) else Spacer(Modifier.size(size))
}

private val cardItem @Composable get() = ListItemDefaults.colors(containerColor = MaterialTheme.colorScheme.surfaceContainerLow)

// ---- Profiles and settings -------------------------------------------------------------------------

@OptIn(ExperimentalLayoutApi::class)
@Composable
fun HomeTab(m: Model, makeDefault: () -> Unit) {
    val ctx = LocalContext.current
    m.tick
    val store = m.store
    val categories = store.categories
    val live = store.live()
    val relayed = Profiles.relayTarget(ctx) != null
    val listState = rememberLazyListState()
    var adding by rememberSaveable { mutableStateOf(false) }
    var managing by rememberSaveable { mutableStateOf(false) }
    var removing by remember { mutableStateOf<Category?>(null) }

    LazyColumn(
        state = listState,
        modifier = Modifier.fillMaxSize().fadeMoreBelow(listState),
        contentPadding = PaddingValues(16.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp),
    ) {
        if (!store.paused && Updates.showBanner(ctx)) item(key = "update") { UpdateBanner() }
        item(key = "routing-overview") { RoutingOverview(m, live, relayed, makeDefault) }
        item(key = "profile-actions") {
            FlowRow(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
                Text(
                    "Profiles", style = MaterialTheme.typography.titleLarge, fontWeight = FontWeight.SemiBold,
                    modifier = Modifier.padding(vertical = 10.dp),
                )
                Row(verticalAlignment = Alignment.CenterVertically) {
                    if (categories.isNotEmpty()) {
                        TextButton(onClick = { managing = !managing }) { Text(if (managing) "Done" else "Manage") }
                    }
                    TextButton(onClick = { adding = true }) { Text("Add profile") }
                }
            }
        }
        if (categories.isEmpty()) {
            item {
                Text("Add a browser profile to choose where links open.", color = MaterialTheme.colorScheme.onSurfaceVariant)
            }
        } else items(categories, key = { "profile/${it.name}" }) { category ->
            val current = category.name == live?.name
            val installed = m.isInstalled(category)
            ProfileRow(
                m, category,
                selected = current,
                active = current && m.isDefault && !store.paused && !relayed && installed,
                onSelect = if (managing || !installed || store.paused || relayed) null else {
                    { if (!current) { store.active = category.name; m.changed() } }
                },
                onRemove = if (managing) { { removing = category } } else null,
            )
        }
        if (Profiles.isWorkCopy(ctx) && !relayed) item {
            Text(
                "This work profile routes links on its own until it can connect to LinkPilot in your personal profile.",
                style = MaterialTheme.typography.bodyMedium, color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
        }
    }
    if (adding) AddCategoryDialog(m) { adding = false }
    removing?.let { category ->
        AlertDialog(
            onDismissRequest = { removing = null },
            title = { Text("Remove ${category.name}?") },
            text = { Text("Rules for this profile stay saved. LinkPilot skips them until the profile is added again.") },
            confirmButton = { TextButton(onClick = {
                store.categories = store.categories.filter { it.name != category.name }
                if (store.categories.isEmpty()) managing = false
                removing = null
                m.changed()
            }) { Text("Remove") } },
            dismissButton = { TextButton(onClick = { removing = null }) { Text("Cancel") } },
        )
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun RoutingOverview(m: Model, live: Category?, relayed: Boolean, makeDefault: () -> Unit) {
    val store = m.store
    val colors = MaterialTheme.colorScheme
    val active = m.isDefault && !store.paused && !relayed && live != null && m.isInstalled(live)
    Card(
        Modifier.fillMaxWidth(),
        colors = CardDefaults.cardColors(containerColor = if (active) colors.primaryContainer else colors.surfaceContainerHigh),
        border = BorderStroke(1.dp, colors.outlineVariant),
    ) {
        Column(Modifier.fillMaxWidth().padding(16.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
            if (active) {
                Text("Links open in", style = MaterialTheme.typography.labelLarge, color = colors.onSurfaceVariant)
                Row(horizontalArrangement = Arrangement.spacedBy(12.dp), verticalAlignment = Alignment.CenterVertically) {
                    CategoryIcon(m, live, 44.dp)
                    Column(Modifier.weight(1f)) {
                        Text(live.name, style = MaterialTheme.typography.headlineSmall, fontWeight = FontWeight.SemiBold)
                        Text(m.label(live), style = MaterialTheme.typography.bodyMedium, color = colors.onSurfaceVariant)
                    }
                }
                if (store.rulesOn && store.rules.any { it.on }) {
                    Text("Matching rules can choose a different browser.", style = MaterialTheme.typography.bodyMedium)
                }
            } else {
                val (title, detail) = when {
                    store.paused -> "LinkPilot is paused" to "Links pass through unchanged."
                    !m.isDefault -> "Set your default browser" to
                        (m.currentDefault?.let { "Android currently sends links to $it." }
                            ?: "Choose LinkPilot in Android settings to route links here.")
                    relayed -> "Managed in your personal profile" to "This copy forwards work links to your personal LinkPilot settings."
                    live == null -> "No active profile" to "Android lets you choose a browser until a profile is available."
                    else -> "Browser unavailable" to "Choose another profile or reinstall ${m.label(live)}."
                }
                Text(title, style = MaterialTheme.typography.headlineSmall, fontWeight = FontWeight.SemiBold)
                Text(detail, style = MaterialTheme.typography.bodyMedium, color = colors.onSurfaceVariant)
            }
            FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                if (store.paused) {
                    Button(onClick = { store.paused = false; m.changed() }) { Text("Resume") }
                } else {
                    if (!m.isDefault) Button(onClick = makeDefault) { Text("Make default") }
                    OutlinedButton(onClick = { store.paused = true; m.changed() }) { Text("Pause") }
                }
            }
        }
    }
}

@Composable
private fun ProfileRow(
    m: Model, category: Category, selected: Boolean, active: Boolean,
    onSelect: (() -> Unit)?, onRemove: (() -> Unit)?,
) {
    val colors = MaterialTheme.colorScheme
    val modifier = Modifier.fillMaxWidth().let { row ->
        if (onSelect == null) row else row.selectable(selected, onClick = onSelect, role = Role.RadioButton)
    }
    Surface(
        shape = MaterialTheme.shapes.medium,
        color = if (active) colors.primaryContainer else colors.surfaceContainerLow,
        border = BorderStroke(1.dp, colors.outlineVariant),
    ) {
        Column(modifier.padding(12.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
            Row(horizontalArrangement = Arrangement.spacedBy(12.dp), verticalAlignment = Alignment.CenterVertically) {
                CategoryIcon(m, category)
                Column(Modifier.weight(1f)) {
                    Text(category.name, style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.SemiBold)
                    Text(
                        if (m.isInstalled(category)) m.label(category) else "Browser unavailable",
                        style = MaterialTheme.typography.bodyMedium, color = colors.onSurfaceVariant,
                    )
                }
                if (active) Tag("Active", colors.surface, colors.primary)
                else if (selected) Tag("Selected", colors.secondaryContainer, colors.onSecondaryContainer)
            }
            if (onRemove != null) TextButton(
                onClick = onRemove,
                modifier = Modifier.align(Alignment.End).semantics { contentDescription = "Remove ${category.name}" },
            ) { Text("Remove") }
        }
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
fun LinkPilotSettings(m: Model, makeDefault: () -> Unit, openSettings: () -> Unit) {
    val listState = rememberLazyListState()
    LazyColumn(
        state = listState,
        modifier = Modifier.fillMaxSize().fadeMoreBelow(listState),
        contentPadding = PaddingValues(16.dp), verticalArrangement = Arrangement.spacedBy(12.dp),
    ) {
        item {
            SectionCard("Appearance") {
                FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    Appearance.entries.forEach { option ->
                        FilterChip(
                            selected = m.appearance == option,
                            onClick = { m.changeAppearance(option) },
                            label = { Text(option.name) },
                        )
                    }
                }
            }
        }
        item {
            val current = m.currentDefault
            val status = when {
                m.isDefault -> "LinkPilot is your default browser."
                current != null -> "$current is your default browser."
                else -> "Choose who handles links from Android apps."
            }
            SectionCard("Default browser", status) {
                FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    if (!m.isDefault) Button(onClick = makeDefault) { Text("Make default") }
                    TextButton(onClick = openSettings) { Text("Open Android settings") }
                }
            }
        }
    }
}

@Composable
fun LinkPilotAppInfo(m: Model, showSetup: () -> Unit, showGuide: () -> Unit) {
    val ctx = LocalContext.current
    val listState = rememberLazyListState()
    LazyColumn(
        state = listState,
        modifier = Modifier.fillMaxSize().fadeMoreBelow(listState),
        contentPadding = PaddingValues(16.dp), verticalArrangement = Arrangement.spacedBy(12.dp),
    ) {
        item { UpdateSection(m) }
        item {
            SectionCard("About LinkPilot", "Your links stay on this phone", info = listOf(
                "LinkPilot can route links from other apps when it is your default browser.",
                "Some apps open links themselves. Those links never reach LinkPilot.",
                "To use a browser in your work profile, install LinkPilot in that profile too.",
            )) {
                val version = remember { ctx.packageManager.getPackageInfo(ctx.packageName, 0).versionName }
                Text("Version $version · © 2026 Husarp", style = MaterialTheme.typography.bodyMedium)
                TextButton(onClick = showGuide) { Text("Take the short guide") }
                TextButton(onClick = showSetup) { Text("Show the setup again") }
            }
        }
    }
}

private fun Modifier.fadeMoreBelow(state: LazyListState): Modifier = graphicsLayer {
    compositingStrategy = CompositingStrategy.Offscreen
}.drawWithContent {
    drawContent()
    if (state.canScrollForward) {
        drawRect(
            Brush.verticalGradient(
                colors = listOf(Color.Black, Color.Transparent),
                startY = (size.height - 36.dp.toPx()).coerceAtLeast(0f),
                endY = size.height,
            ),
            blendMode = BlendMode.DstIn,
        )
    }
}

@Composable
fun AddCategoryDialog(m: Model, close: () -> Unit) {
    m.tick   // coming back from Android's "allow connection" page shows the work profile's browsers
    val ctx = LocalContext.current
    val browsers = remember { Browsers.all(ctx) }
    val others = remember { Profiles.others(ctx) }
    var name by remember { mutableStateOf("") }
    var chosen by remember { mutableStateOf<Category?>(null) }   // its browser (and profile); the name is added on Add
    val taken = m.store.categories.any { it.name.equals(name.trim(), ignoreCase = true) }
    fun pick(c: Category, label: String) { chosen = c; if (name.isBlank()) name = label }

    AlertDialog(
        onDismissRequest = close,
        title = { Text("Add a profile") },
        text = {
            Column(Modifier.heightIn(max = 480.dp).verticalScroll(rememberScrollState())) {
                OutlinedTextField(value = name, onValueChange = { name = it }, label = { Text("Profile name") }, singleLine = true,
                                  isError = taken, supportingText = { if (taken) Text("There is one with this name already") })
                Text("Browser", style = MaterialTheme.typography.titleMedium, modifier = Modifier.padding(top = 12.dp))
                if (browsers.isEmpty()) Text("No browsers found on this phone.")
                browsers.forEach { b ->
                    val c = Category("", b.pkg)
                    Row(
                        Modifier.fillMaxWidth().heightIn(min = 48.dp)
                            .selectable(chosen == c, onClick = { pick(c, b.label) }, role = Role.RadioButton),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(8.dp),
                    ) {
                        RadioButton(selected = chosen == c, onClick = null)
                        AppIcon(b.pkg)
                        Text(b.label)
                    }
                }
                others.forEach { user -> WorkProfileBrowsers(m, user, chosen) { c, label -> pick(c, label) } }
            }
        },
        confirmButton = {
            val browser = chosen
            if (browser != null && name.isNotBlank() && !taken) {
                TextButton(onClick = {
                    val store = m.store
                    store.categories = store.categories + browser.copy(name = name.trim())
                    if (store.categories.size == 1) store.active = name.trim()
                    m.changed()
                    close()
                }) { Text("Add") }
            }
        },
        dismissButton = { TextButton(onClick = close) { Text("Cancel") } })
}

// The browsers in the work profile (Island's) - or what is still needed before they can be used.
@Composable
fun WorkProfileBrowsers(m: Model, user: android.os.UserHandle, chosen: Category?, pick: (Category, String) -> Unit) {
    m.tick
    val ctx = LocalContext.current
    val serial = remember(user) { Profiles.serial(ctx, user) }
    val state = Profiles.state(ctx, user)
    var everything by remember { mutableStateOf(false) }
    val small = MaterialTheme.typography.bodySmall
    Text("In the work profile", style = MaterialTheme.typography.titleMedium, modifier = Modifier.padding(top = 12.dp))
    when (state) {
        Profiles.State.TooOld -> Text("Needs Android 11 or newer.", style = small)
        Profiles.State.NotInstalled -> {
            Text("Install LinkPilot in the work profile too (in Island: clone it). Then its browsers show here.", style = small)
            IslandButton()
        }
        Profiles.State.CanAsk -> {
            Text("LinkPilot needs Android's permission to reach its copy there.", style = small)
            TextButton(onClick = { Profiles.askIntent(ctx)?.let { ctx.startActivity(it.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) } }) {
                Text("Allow the connection")
            }
        }
        Profiles.State.NotAllowed -> Text("The work profile's app (Island) offers no switch for this. Allow it once from a " +
            "computer:\nadb shell appops set ${ctx.packageName} INTERACT_ACROSS_PROFILES allow", style = small)
        Profiles.State.Ready -> {
            val apps = remember(user) { Profiles.apps(ctx, user) }
            val here = remember { Browsers.all(ctx).map { it.pkg }.toSet() }
            val browsers = apps.filter { it.pkg in here || Profiles.isBrowser(ctx, it.pkg) }
            (if (everything) apps else browsers).forEach { a ->
                val c = Category("", a.pkg, serial)
                Row(Modifier.fillMaxWidth().clickable { pick(c, "${a.label} (work)") }, verticalAlignment = Alignment.CenterVertically) {
                    RadioButton(selected = chosen == c, onClick = { pick(c, "${a.label} (work)") })
                    val icon = remember(a.pkg) { Profiles.icon(ctx, a.pkg, user)?.toBitmap(96, 96)?.asImageBitmap() }
                    if (icon != null) Image(icon, null, Modifier.size(36.dp)) else Spacer(Modifier.size(36.dp))
                    Spacer(Modifier.width(8.dp)); Text(a.label)
                }
            }
            if (browsers.isEmpty() && !everything) Text("No browsers found there.", style = small)
            TextButton(onClick = { everything = !everything }) { Text(if (everything) "Show only browsers" else "Show all its apps") }
        }
    }
}

// Opens Island, where LinkPilot is cloned into the work profile - only if Island is installed (it lets
// no other app clone an app).
@Composable
fun IslandButton() {
    val ctx = LocalContext.current
    val island = remember { Profiles.islandIntent(ctx) } ?: return
    OutlinedButton(onClick = { try { ctx.startActivity(island) } catch (_: Exception) { } }) { Text("Open Island") }
    Text("There: tap LinkPilot, then Clone.", style = MaterialTheme.typography.bodySmall)
}

// ---- Shortcuts: Quick Settings tiles, home-screen widgets -----------------------------------------

@Composable
fun ShortcutsTab(m: Model) {
    m.tick
    val ctx = LocalContext.current
    var picking by remember { mutableStateOf<Tiles.Kind?>(null) }
    val noPin = "If nothing appears: long-press an empty spot on the home screen › Widgets › LinkPilot."

    LazyColumn(contentPadding = PaddingValues(16.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
        item { PageTitle("Shortcuts", "Switch without opening the app") }
        item {
            SectionCard("Next browser", "The tile and the widget", info = listOf(
                "Smart queue on: a tap goes back to the category used before, so one tap flips back.",
                "More taps in a row: go on through the rest, as Alt+Tab does on a computer.",
                "Smart queue off: each tap goes to the next category in the list.")) {
                SwitchRow("Smart queue", "Next goes back to the category used before", m.store.smartQueue) {
                    m.store.smartQueue = it; m.changed()
                }
            }
        }
        item {
            SectionCard("Quick Settings tiles", "In the panel you pull down from the top", info = listOf(
                "Live category: Next browser and Choose browser show it.",
                "Long press: on any tile, opens LinkPilot.",
                "Add: asks Android to place the tile - \"Add tile / Do not add tile\" is Android's own question.",
                "By hand: pull down the panel › pencil › drag the tiles up.")) {
                for (kind in Tiles.kinds) {
                    Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.padding(top = 4.dp)) {
                        Box(Modifier.size(44.dp).background(MaterialTheme.colorScheme.secondaryContainer, CircleShape),
                            contentAlignment = Alignment.Center) {
                            Icon(painterResource(Tiles.iconOf(ctx, kind)), null, Modifier.size(24.dp),
                                 tint = MaterialTheme.colorScheme.onSecondaryContainer)
                        }
                        Spacer(Modifier.width(12.dp))
                        Column(Modifier.weight(1f)) {
                            Text(ctx.getString(kind.label), style = MaterialTheme.typography.titleMedium)
                            Text(when (kind) {
                                     Tiles.next -> "Each tap: the next category"
                                     Tiles.choose -> "A tap: the list to choose from"
                                     else -> "A tap: cleans the link you copied"
                                 }, style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
                        }
                    }
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.padding(start = 56.dp)) {
                        if (Build.VERSION.SDK_INT >= 33) OutlinedButton(onClick = { addTile(ctx, kind) }) { Text("Add") }
                        OutlinedButton(onClick = { picking = kind }) { Text("Change icon") }
                    }
                }
            }
        }
        item {
            SectionCard("Home-screen widgets", "They show the live category and its browser's icon") {
                for ((next, name, line) in listOf(Triple(true, R.string.tile_next, "Each tap: the next category"),
                                                  Triple(false, R.string.tile_choose, "A tap: the list to choose from"))) {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Column(Modifier.weight(1f)) {
                            Text(ctx.getString(name), style = MaterialTheme.typography.titleMedium)
                            Text(line, style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
                        }
                        OutlinedButton(onClick = { if (!Widgets.pin(ctx, next)) Toast.makeText(ctx, noPin, Toast.LENGTH_LONG).show() }) {
                            Text("Add")
                        }
                    }
                }
                Text("Or: long-press the home screen › Widgets › LinkPilot", style = MaterialTheme.typography.bodySmall,
                     color = MaterialTheme.colorScheme.onSurfaceVariant)
            }
        }
    }
    picking?.let { kind -> IconPicker(m, kind) { picking = null } }
}

// A choice of simple shapes for a tile - Android draws tile icons in one colour, so a browser's
// own coloured icon would come out as a plain blob.
@Composable
fun IconPicker(m: Model, kind: Tiles.Kind, close: () -> Unit) {
    val ctx = LocalContext.current
    val now = m.store.tileIcon(kind.key) ?: kind.defaultIcon
    AlertDialog(
        onDismissRequest = close,
        title = { Text("Icon for \"${ctx.getString(kind.label)}\"") },
        text = {
            Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                Tiles.icons.chunked(4).forEach { row ->
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        row.forEach { (name, res) ->
                            Box(Modifier.size(56.dp)
                                    .background(if (name == now) MaterialTheme.colorScheme.primaryContainer else MaterialTheme.colorScheme.surfaceVariant,
                                                CircleShape)
                                    .clickable { m.store.setTileIcon(kind.key, name); m.changed(); close() },
                                contentAlignment = Alignment.Center) {
                                Icon(painterResource(res), name, Modifier.size(28.dp))
                            }
                        }
                    }
                }
            }
        },
        confirmButton = { TextButton(onClick = close) { Text("Cancel") } })
}

@RequiresApi(33)
fun addTile(ctx: Context, kind: Tiles.Kind) {
    ctx.getSystemService(StatusBarManager::class.java).requestAddTileService(
        ComponentName(ctx, kind.service), ctx.getString(kind.label),
        android.graphics.drawable.Icon.createWithResource(ctx, Tiles.iconOf(ctx, kind)), ctx.mainExecutor) { }
}

// ---- Rules -------------------------------------------------------------------------------------------

@Composable
fun RulesTab(m: Model) {
    m.tick
    val store = m.store
    val rules = store.rules
    val cats = store.categories
    var adding by remember { mutableStateOf<String?>(null) }   // "app", "address" or "word": the rule being added
    var removing by remember { mutableStateOf<Int?>(null) }    // the rule asked about, by its place

    val listState = rememberLazyListState()
    LazyColumn(state = listState, modifier = Modifier.fillMaxSize().fadeMoreBelow(listState),
               contentPadding = PaddingValues(16.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
        item { PageTitle("Link rules", "Send some links to their own category") }
        item { RulePreviewCard(m) }
        item {
            SectionCard("Rules", "From an app, to an address, or with a keyword", info = listOf(
                "Order: the first rule that matches decides - rules win over the live category.",
                "Use rules off: every link goes to the live category; your rules are kept.",
                "App rules: work when Android says which app sent the link - most apps do. For the rest, use an address rule.",
                "Keyword rules: a whole word in the link - not part of a word, nor a parameter's name.")) {
                SwitchRow("Use rules", "Off: every link goes to the live category", store.rulesOn) { store.rulesOn = it; m.changed() }
                HorizontalDivider()
                if (rules.isEmpty()) Column {
                    Text("No rules yet.", fontWeight = FontWeight.Bold)
                    Text(if (cats.size < 2) "Add a second profile first."
                         else "Send links from one app or site to its own category.",
                         style = MaterialTheme.typography.bodyMedium, color = MaterialTheme.colorScheme.onSurfaceVariant)
                }
                Text("Add a rule:", style = MaterialTheme.typography.titleSmall)
                // a label too long for its button goes onto two lines; all three keep the same height
                Row(Modifier.height(IntrinsicSize.Min), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    for ((kind, name, says) in listOf(Triple("app", "App", "Add an app rule"),
                                                     Triple("address", "Address", "Add an address rule"),
                                                     Triple("word", "Keyword", "Add a keyword rule")))
                        OutlinedButton(onClick = { adding = kind }, enabled = cats.isNotEmpty(),
                                       modifier = Modifier.weight(1f).fillMaxHeight().semantics { contentDescription = says },
                                       contentPadding = PaddingValues(horizontal = 8.dp, vertical = 8.dp)) {
                            Text(name, textAlign = TextAlign.Center)
                        }
                }
            }
        }
        itemsIndexed(rules) { i, r ->
            val target = cats.firstOrNull { it.name.equals(r.category, ignoreCase = true) }
            ListItem(
                colors = cardItem,
                leadingContent = { Switch(checked = r.on, onCheckedChange = { on ->
                    store.rules = rules.toMutableList().also { it[i] = r.copy(on = on) }; m.changed() }) },
                // the app's icon (app rules), and the icon of the browser its links open in
                headlineContent = { Row(verticalAlignment = Alignment.CenterVertically) {
                    if (r.byApp) SmallIcon(visibleAppIcon(m, Profiles.appKey(r.match, r.profile)))
                    Text(if (r.byApp) "From ${r.shown}" else if (r.byWord) "Word: ${r.shown}" else r.shown)
                } },
                supportingContent = { Row(verticalAlignment = Alignment.CenterVertically) {
                    Text("→ ")
                    if (target != null) SmallIcon(visibleCategoryIcon(m, target))
                    Text(r.category + if (target == null) "  (category gone - skipped)" else "")
                } },
                trailingContent = {
                    IconButton(onClick = { removing = i }) { Icon(Icons.Default.Delete, "Remove") }
                })
        }
    }
    adding?.let { kind -> AddRuleDialog(m, kind) { adding = null } }
    removing?.let { i -> rules.getOrNull(i)?.let { r ->
        AlertDialog(
            onDismissRequest = { removing = null },
            title = { Text("Remove this rule?") },
            text = { Text((if (r.byApp) "From ${r.shown}" else if (r.byWord) "Word: ${r.shown}" else r.shown) + "  →  " + r.category) },
            confirmButton = { TextButton(onClick = {
                store.rules = store.rules.filterIndexed { j, _ -> j != i }; removing = null; m.changed()
            }) { Text("Remove") } },
            dismissButton = { TextButton(onClick = { removing = null }) { Text("Cancel") } })
    } }
}

private data class RoutingPreview(val opensIn: String, val why: String, val url: String)

@Composable
private fun RulePreviewCard(m: Model) {
    val ctx = LocalContext.current
    var link by rememberSaveable { mutableStateOf("") }
    var source by rememberSaveable { mutableStateOf("") }
    var picking by remember { mutableStateOf(false) }
    var preview by remember(m.tick) { mutableStateOf<RoutingPreview?>(null) }
    val url = link.trim()
    val valid = Cleaner.isWebLink(url) && Cleaner.hostOf(url) != null && url.none { it.isWhitespace() }
    SectionCard("Test a link") {
        OutlinedTextField(link, { link = it; preview = null }, modifier = Modifier.fillMaxWidth(),
                          label = { Text("Link") }, singleLine = true,
                          isError = url.isNotEmpty() && !valid,
                          supportingText = if (url.isNotEmpty() && !valid) {
                              { Text("Enter a full link starting with https:// or http://") }
                          } else null)
        Column {
            Text("Source app", style = MaterialTheme.typography.labelMedium, color = MaterialTheme.colorScheme.onSurfaceVariant)
            OutlinedButton(onClick = { picking = true }, modifier = Modifier.fillMaxWidth()) {
                Text(if (source.isEmpty()) "No source app" else m.appLabel(source), modifier = Modifier.weight(1f))
                Icon(Icons.Default.KeyboardArrowDown, null)
            }
        }
        Button(onClick = { preview = previewRouting(ctx, m.store, url, source) }, enabled = valid) { Text("Preview routing") }
        preview?.let { result ->
            Card(Modifier.fillMaxWidth(), colors = CardDefaults.cardColors(containerColor = MaterialTheme.colorScheme.primaryContainer)) {
                Column(Modifier.padding(12.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
                    Text("Opens in", style = MaterialTheme.typography.labelMedium)
                    Text(result.opensIn, style = MaterialTheme.typography.titleMedium)
                    Text(result.why, style = MaterialTheme.typography.bodyMedium)
                }
            }
            Detail("Link sent to the browser", result.url)
        }
    }
    if (picking) PreviewSourceDialog(m, close = { picking = false }) { key ->
        source = key
        preview = null
        picking = false
    }
}

private fun previewRouting(ctx: Context, store: Store, url: String, source: String): RoutingPreview {
    val (pkg, profile) = Profiles.splitKey(source)
    if (!Browsers.isDefault(ctx)) {
        val browser = Browsers.currentDefault(ctx)?.let { Browsers.label(ctx, it) } ?: "Android link handler"
        return RoutingPreview(browser, "LinkPilot is not your default browser", url)
    }
    if (store.paused) {
        val browser = if (profile != null && Profiles.user(ctx, profile) != null) "Original browser in work profile"
                      else Browsers.unchangedTargets(ctx, store).firstOrNull()?.let { Browsers.label(ctx, it) } ?: "No browser available"
        return RoutingPreview(browser, "LinkPilot is paused", url)
    }
    if (profile == null && Profiles.relayTarget(ctx) != null)
        return RoutingPreview("LinkPilot in personal profile", "The personal profile decides where the link opens", url)
    val plan = Router.plan(ctx, store, url, pkg.ifEmpty { null }, profile)
    val destination = plan.choice.category?.let { "${it.name} · ${Browsers.label(ctx, it)}" }
    val fallback = if (destination == null && Browsers.all(ctx).isEmpty()) "No browser available" else "Android browser chooser"
    return RoutingPreview(destination ?: fallback, plan.choice.why, plan.cleaned.url)
}

@Composable
private fun PreviewSourceDialog(m: Model, close: () -> Unit, select: (String) -> Unit) {
    var search by rememberSaveable { mutableStateOf("") }
    LaunchedEffect(m) { m.loadRuleApps() }
    val apps = m.ruleApps
    val visible = remember(apps, search) {
        apps.orEmpty().filter { it.label.contains(search.trim(), ignoreCase = true) || it.pkg.contains(search.trim(), ignoreCase = true) }
    }
    AlertDialog(
        onDismissRequest = close,
        title = { Text("Source app") },
        text = {
            Column(Modifier.height((LocalConfiguration.current.screenHeightDp * 0.55f).dp)) {
                OutlinedTextField(search, { search = it }, Modifier.fillMaxWidth(), label = { Text("Find an app") }, singleLine = true)
                TextButton(onClick = { select("") }) { Text("No source app") }
                if (apps == null) Text("Reading your apps…")
                else if (visible.isEmpty()) Text("No apps match")
                else LazyColumn(Modifier.weight(1f)) {
                    items(visible, key = { Profiles.appKey(it.pkg, it.profile) }) { app ->
                        val key = Profiles.appKey(app.pkg, app.profile)
                        ListItem(headlineContent = { Text(app.label) },
                                 leadingContent = { SmallIcon(visibleAppIcon(m, key)) },
                                 modifier = Modifier.clickable { select(key) })
                    }
                }
            }
        },
        confirmButton = { TextButton(onClick = close) { Text("Cancel") } })
}

@Composable
fun AddRuleDialog(m: Model, kind: String, close: () -> Unit) {
    val ctx = LocalContext.current
    val store = m.store
    val byApp = kind == "app"
    val byWord = kind == "word"
    val names = store.categories.map { it.name }
    var category by remember { mutableStateOf(store.live()?.name ?: names.firstOrNull()) }   // the live one to begin with
    // the address or keyword as a TextFieldValue, so a picked hint also puts the cursor at its end
    var field by remember { mutableStateOf(TextFieldValue("")) }
    val address = field.text
    fun pick(site: String) { field = TextFieldValue(site, TextRange(site.length)) }
    var app by remember { mutableStateOf<Browsers.App?>(null) }
    var search by remember { mutableStateOf("") }
    LaunchedEffect(m, byApp) { if (byApp) m.loadRuleApps() }
    val all = m.ruleApps
    val recent = remember { store.recentApps.map { key -> Profiles.splitKey(key).let { (pkg, p) -> Browsers.App(pkg, m.appLabel(key), p) } } }
    fun key(a: Browsers.App) = Profiles.appKey(a.pkg, a.profile)
    fun same(a: Browsers.App, b: Browsers.App?) = b != null && a.pkg == b.pkg && a.profile == b.profile
    val linksFrom = remember(m.log) { m.log.orEmpty().groupingBy { it.from }.eachCount() }
    val recentKeys = remember { store.recentApps }

    // For an app rule the window is tall, and the app list takes all of it but the search box, one
    // line of hint and the one-line category choice.
    val tall = (LocalConfiguration.current.screenHeightDp * 0.65f).dp
    AlertDialog(
        onDismissRequest = close,
        title = { Text(if (byApp) "Links from an app" else if (byWord) "Links with a keyword" else "Links to an address") },
        text = {
            Column(if (byApp) Modifier.height(tall) else Modifier.verticalScroll(rememberScrollState())) {
                if (byApp) {
                    OutlinedTextField(value = search, onValueChange = { search = it }, label = { Text("Find an app") }, singleLine = true)
                    val hints = listOfNotNull(if (recent.isNotEmpty() && search.isBlank()) "opened links lately first" else null,
                                              if (all?.any { it.profile != null } == true) "(work): in the work profile" else null)
                    if (hints.isNotEmpty()) Text(hints.joinToString(" · ").replaceFirstChar { it.uppercase() },
                                                 style = MaterialTheme.typography.bodySmall, modifier = Modifier.padding(top = 4.dp))
                    if (all == null) Text("Reading your apps...", modifier = Modifier.padding(vertical = 12.dp).weight(1f))
                    else {
                        // nothing typed: every app, those that opened links lately first; typed: the
                        // apps it starts (a word of) - most links in the log, then most recent, first -
                        // then those with it anywhere in the name, as on Windows
                        val shown = remember(search, all, linksFrom) {
                            if (search.isBlank()) recent + all.filter { a -> recent.none { same(it, a) } }
                            else {
                                val pool = (recent + all).distinctBy { key(it) }
                                fun name(a: Browsers.App) = a.label.removeSuffix(" (work)")
                                val top = Sites.apps(search, pool, ::name,
                                                     { a -> (linksFrom[key(a)] ?: 0) * 100 + recentKeys.indexOf(key(a)).let { if (it < 0) 0 else 50 - it } },
                                                     limit = Int.MAX_VALUE)
                                val inTop = top.toSet()
                                top + pool.filter { it !in inTop && name(it).contains(search.trim(), ignoreCase = true) }
                            }
                        }
                        LazyColumn(Modifier.weight(1f)) {
                            items(shown, key = { key(it) }) { a ->
                                Row(Modifier.fillMaxWidth().clickable { app = a }, verticalAlignment = Alignment.CenterVertically) {
                                    RadioButton(selected = same(a, app), onClick = { app = a })
                                    val icon = visibleAppIcon(m, key(a))
                                    if (icon != null) Image(icon, null, Modifier.size(36.dp)) else Spacer(Modifier.size(36.dp))
                                    Spacer(Modifier.width(8.dp)); Text(a.label)
                                }
                            }
                        }
                    }
                } else if (byWord) {
                    OutlinedTextField(value = field, onValueChange = { field = it }, singleLine = true,
                                      label = { Text("Keyword - invoice") })
                    SiteHints(m, address, ::pick)   // right under the box, so they show above the keyboard
                    FieldHelp("A whole word: shop.com/invoice/12 and ?q=my+invoice, not invoices or ?invoice=1.")
                    WordPreview(m, address)
                } else {
                    OutlinedTextField(value = field, onValueChange = { field = it }, singleLine = true,
                                      label = { Text("Address - github.com") })
                    SiteHints(m, address, ::pick)
                    FieldHelp("Also every site under it. With a / it is looked for anywhere in the link.")
                }
                HorizontalDivider(Modifier.padding(vertical = 8.dp))
                CategoryChoice(m, category) { category = it }
            }
        },
        confirmButton = {
            TextButton(enabled = category != null && (if (byApp) app != null else if (byWord) Router.keyword(address) != null
                                                      else Router.cleanAddress(address).isNotEmpty()), onClick = {
                val rule = if (byApp) Rule(true, true, app!!.label, app!!.pkg, category!!, app!!.profile)
                           else if (byWord) Rule(true, false, address.trim(), Router.keyword(address)!!, category!!, byWord = true)
                           else Rule(true, false, Router.cleanAddress(address), Router.cleanAddress(address).lowercase(), category!!)
                store.rules = store.rules + rule
                m.changed(); close()
            }) { Text("Add") }
        },
        dismissButton = { TextButton(onClick = close) { Text("Cancel") } })
}

// The sites you may be looking for, under an address or keyword box: your own (from the link log)
// before you type, then yours and popular ones that start with what you typed (Sites). A tap puts
// it in the box and closes the list until you type again.
@Composable
fun SiteHints(m: Model, typed: String, pick: (String) -> Unit) {
    val used = remember(m.log) { Sites.used(m.log.orEmpty().filter { it.openedIn != "(copied)" }.map { it.opened }) }
    var picked by remember { mutableStateOf<String?>(null) }
    if (typed == picked) return
    val count = remember(used) { used.toMap() }
    val hints = remember(typed, used) { Sites.suggest(typed, used).filter { it != typed.trim().lowercase() } }
    if (hints.isEmpty()) return
    Column(Modifier.padding(top = 4.dp).semantics { liveRegion = LiveRegionMode.Polite }) {
        if (typed.isBlank()) Text("Your sites", style = MaterialTheme.typography.labelMedium,
                                  color = MaterialTheme.colorScheme.onSurfaceVariant)
        hints.forEach { site ->
            Row(Modifier.fillMaxWidth().clickable(role = Role.Button, onClickLabel = "Use this site") { picked = site; pick(site) }
                    .heightIn(min = 48.dp).padding(horizontal = 4.dp),
                verticalAlignment = Alignment.CenterVertically) {
                Text(site, Modifier.weight(1f), maxLines = 1, overflow = TextOverflow.Ellipsis)
                count[site]?.let { Text(if (it == 1) "1 link" else "$it links", style = MaterialTheme.typography.bodySmall,
                                        color = MaterialTheme.colorScheme.onSurfaceVariant) }
            }
        }
    }
}

// The help line under a box, below its hints - as an OutlinedTextField's supportingText looks.
@Composable
fun FieldHelp(text: String) {
    Text(text, style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.onSurfaceVariant,
         modifier = Modifier.padding(start = 16.dp, top = 4.dp, end = 16.dp))
}

// Which links in the link log a keyword would match, by site - so a word that catches too much shows
// before the rule is made.
@Composable
fun WordPreview(m: Model, keyword: String) {
    val opened = m.log.orEmpty().filter { it.openedIn != "(copied)" }
    val say = when {
        Router.keyword(keyword) == null -> if (keyword.isBlank()) null else "At least 3 letters or digits."
        opened.isEmpty() -> "No links in the link log to try it on."
        else -> {
            val hits = opened.filter { Router.hasWord(keyword, it.opened) }
            val sites = hits.groupBy { Cleaner.hostOf(it.opened)?.removePrefix("www.") ?: "" }.toList().sortedByDescending { it.second.size }
            "Would match ${hits.size} of the ${opened.size} links you opened" +
                sites.take(6).joinToString("") { "\n${it.first} - ${it.second.size}" } +
                if (sites.size > 6) "\nand ${sites.size - 6} more sites" else ""
        }
    }
    if (say != null) Text(say, style = MaterialTheme.typography.bodySmall, modifier = Modifier.padding(top = 4.dp))
}

// "Open them in  [Brave ▾]" - one line, so the list above it keeps the room; tap it for the categories,
// each with its browser's icon.
@Composable
fun CategoryChoice(m: Model, chosen: String?, choose: (String) -> Unit) {
    var open by remember { mutableStateOf(false) }
    val cats = m.store.categories
    Row(verticalAlignment = Alignment.CenterVertically) {
        Text("Open them in", style = MaterialTheme.typography.titleMedium)
        Spacer(Modifier.width(12.dp))
        Box {
            OutlinedButton(onClick = { open = true }) {
                cats.firstOrNull { it.name == chosen }?.let { SmallIcon(visibleCategoryIcon(m, it)) }
                Text((chosen ?: "Choose") + "  ▾")
            }
            DropdownMenu(expanded = open, onDismissRequest = { open = false }) {
                cats.forEach { c ->
                    DropdownMenuItem(text = { Text(c.name) }, onClick = { choose(c.name); open = false },
                                     leadingIcon = { val icon = visibleCategoryIcon(m, c)
                                                     if (icon != null) Image(icon, null, Modifier.size(24.dp)) })
                }
            }
        }
    }
}

// ---- Cleaning: opened links, copied links, try a link, what gets removed -------------------------

@Composable
fun CleaningTab(m: Model) {
    val store = m.store
    val options = remember(m.tick) { store.cleanOptions() }
    val groups = remember { Cleaner.parts.groupBy(::siteGroup) }
    var expandedGroups by rememberSaveable { mutableStateOf(arrayListOf<String>()) }
    val listState = rememberLazyListState()
    fun toggle(group: String) {
        expandedGroups = ArrayList(expandedGroups).apply { if (!remove(group)) add(group) }
    }
    var tryLink by rememberSaveable {
        mutableStateOf("https://www.google.com/url?q=https://www.youtube.com/watch%3Fv%3DdQw4w9WgXcQ%26si%3DxYz123&sa=D&utm_source=chat")
    }
    val tried = remember(tryLink, options) { Cleaner.apply(tryLink.trim(), options) }

    LazyColumn(state = listState, modifier = Modifier.fillMaxSize().fadeMoreBelow(listState),
               contentPadding = PaddingValues(16.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
        item { PageTitle("Link cleaning") }
        item {
            SectionCard("Opened links", info = listOf(
                "Tracking: parts that say where a click came from - utm_source, fbclid, YouTube's si, shops' own. The page " +
                    "is the same without them.",
                "Redirects: middlemen such as google.com/url?q=... that learn where you go. The real link inside opens directly.",
                "The link log shows what was taken out.",
                "LinkPilot cleans links it receives from other apps. Browsers handle the links you tap inside them.")) {
                SwitchRow("Clean links before opening", "Remove tracking parts such as utm_source and fbclid", store.cleanOn) { store.cleanOn = it; m.changed() }
                SwitchRow("Skip redirects", "google.com/url?q=... and 14 more", store.unwrapOn) { store.unwrapOn = it; m.changed() }
            }
        }
        item { CopiedLinksCard(m) }
        item { SiteExceptionsCard(m) }
        item {
            SectionCard("Notifications") {
                SwitchRow("Quiet mode", "Hide cleaning popups. Links still get cleaned and logged.", store.quietCleaning) {
                    store.quietCleaning = it; m.changed()
                }
            }
        }
        item {
            SectionCard("Try a link", "See what a link becomes") {
                OutlinedTextField(value = tryLink, onValueChange = { tryLink = it }, label = { Text("A link") }, modifier = Modifier.fillMaxWidth())
                Text(tried.url, style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.SemiBold)
                Text(if (tryLink.isBlank()) "" else tried.changes.ifEmpty { "nothing to change" },
                     style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
            }
        }
        trackingGroups(m, options, groups, expandedGroups, ::toggle)
    }
}

@Composable
private fun SiteExceptionsCard(m: Model) {
    val store = m.store
    var website by rememberSaveable { mutableStateOf("") }
    var includeSubdomains by rememberSaveable { mutableStateOf(false) }
    val host = Cleaner.exceptionHost(website)
    val invalid = website.isNotBlank() && host == null
    SectionCard("Site exceptions", "Open and copy links from these sites unchanged") {
        OutlinedTextField(website, { website = it }, Modifier.fillMaxWidth(), label = { Text("Website") }, singleLine = true,
                          isError = invalid, supportingText = if (invalid) {{ Text("Enter a hostname such as example.com") }} else null)
        Row(Modifier.fillMaxWidth().toggleable(value = includeSubdomains, role = Role.Checkbox, onValueChange = { includeSubdomains = it })
                .heightIn(min = 48.dp), verticalAlignment = Alignment.CenterVertically) {
            Checkbox(checked = includeSubdomains, onCheckedChange = null)
            Spacer(Modifier.width(8.dp))
            Text("Include subdomains")
        }
        Button(enabled = host != null, onClick = {
            if (host != null) {
                store.siteExceptions = (store.siteExceptions.filterNot { it.host == host } + Cleaner.SiteException(host, includeSubdomains))
                    .sortedBy { it.host }
                website = ""
                includeSubdomains = false
                m.changed()
            }
        }) { Text("Add exception") }
        store.siteExceptions.forEach { exception ->
            ListItem(
                colors = cardItem,
                headlineContent = { Text(exception.host, maxLines = 1, overflow = TextOverflow.Ellipsis) },
                supportingContent = { Text(if (exception.includeSubdomains) "Includes subdomains" else "Exact host only") },
                trailingContent = { TextButton(onClick = {
                    store.siteExceptions = store.siteExceptions.filterNot { it.host == exception.host }
                    m.changed()
                }, modifier = Modifier.semantics { contentDescription = "Remove exception for ${exception.host}" }) { Text("Remove") } })
        }
    }
}

// Copied links: cleaned by themselves (CopyWatch.kt) if that is on - it needs LinkPilot allowed
// in Android's Accessibility settings too - and always on a tap.
@Composable
fun CopiedLinksCard(m: Model) {
    m.tick   // coming back from Android's settings shows whether the service is on now
    val ctx = LocalContext.current
    val store = m.store
    SectionCard("Copied links", "Links you copy, before you paste", info = listOf(
        "Why Accessibility: Android lets an app read what you copied only while it is on screen.",
        "What it hears: only the system's own \"copied\" preview - never other apps. Nothing is kept or sent anywhere.",
        "What changes: only a link on its own. What a password manager copies is left alone.",
        "Android 10-12: they give no sign of a copy - use the button or the tile there.",
        "Also on a tap: the \"Clean copied link\" tile (Shortcuts tab), or Share › Copy clean link.")) {
        if (CopyWatchService.possible) {
            SwitchRow("Clean automatically", "As soon as you copy a link", store.cleanCopiedAuto) { store.cleanCopiedAuto = it; m.changed() }
            if (store.cleanCopiedAuto) {
                if (CopyWatchService.enabled(ctx)) Text("✓  On - copied links are cleaned by themselves",
                                                       color = MaterialTheme.colorScheme.primary, fontWeight = FontWeight.SemiBold)
                else AccessibilityStepsCard()
            }
        } else {
            Text("Not possible on Android 10-12 - use the button below, or the tile.", style = MaterialTheme.typography.bodyMedium)
        }
        OutlinedButton(onClick = {
            Clipboard.cleanNow(ctx)?.let { Toast.makeText(ctx, it, Toast.LENGTH_LONG).show() }
            m.changed()
        }, enabled = !store.paused) {
            Text("Clean the copied link now")
        }
    }
}

// What to do in Android's Accessibility settings - one step per line.
@Composable
fun AccessibilityStepsCard() {
    val ctx = LocalContext.current
    Card(colors = CardDefaults.cardColors(containerColor = MaterialTheme.colorScheme.tertiaryContainer)) {
        Column(Modifier.fillMaxWidth().padding(16.dp), verticalArrangement = Arrangement.spacedBy(14.dp)) {
            Text("One more step: allow it in Accessibility", style = MaterialTheme.typography.titleLarge, fontWeight = FontWeight.Bold,
                 color = MaterialTheme.colorScheme.onTertiaryContainer)
            NumberedSteps(listOf(
                "Tap Open Accessibility settings below",
                "Choose Downloaded apps (or Installed apps)",
                "Tap LinkPilot and switch it on",
                "Confirm with Allow"))
            Button(onClick = { openAccessibility(ctx) }, modifier = Modifier.fillMaxWidth()) { Text("Open Accessibility settings") }
            Text("If Android says the setting is restricted: Settings › Apps › LinkPilot › ⋮ (top right) › Allow restricted " +
                 "settings - then try again.", style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.onTertiaryContainer)
        }
    }
}

// Straight to LinkPilot's own switch where Android allows it, otherwise the Accessibility page.
fun openAccessibility(ctx: Context) {
    val own = Intent("android.settings.ACCESSIBILITY_DETAILS_SETTINGS")
        .putExtra(Intent.EXTRA_COMPONENT_NAME, ComponentName(ctx, CopyWatchService::class.java).flattenToString())
    try { ctx.startActivity(own.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) }
    catch (_: Exception) { ctx.startActivity(Intent(Settings.ACTION_ACCESSIBILITY_SETTINGS).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) }
}

private fun LazyListScope.trackingGroups(
    m: Model,
    options: Cleaner.Options,
    groups: Map<String, List<Cleaner.Part>>,
    expanded: List<String>,
    toggle: (String) -> Unit,
) {
    val store = m.store
    item("tracking-heading") {
        PageTitle("What gets removed", "${Cleaner.parts.size} tracking parts and ${Cleaner.redirects.size} redirects")
    }
    fun groupName(title: String) = "tracking-group:$title"
    groups.forEach { (name, parts) ->
        val open = groupName(name) in expanded
        item(groupName(name)) {
            TrackingGroup(name, "${parts.count { options.isOn(it) }} of ${parts.size}", open) { toggle(groupName(name)) }
        }
        if (open) itemsIndexed(parts, key = { index, part -> "tracking:$name:$index:${part.id}" }) { _, part ->
            TickRow(part.name, part.what, options.isOn(part)) { on ->
                store.partsOff = if (on) store.partsOff - part.id else store.partsOff + part.id
                m.changed()
            }
        }
    }
    val redirects = "tracking-redirects"
    val open = redirects in expanded
    item(redirects) {
        TrackingGroup("Redirects skipped", "${Cleaner.redirects.count { options.isOn(it) }} of ${Cleaner.redirects.size}", open) {
            toggle(redirects)
        }
    }
    if (open) itemsIndexed(Cleaner.redirects, key = { index, redirect -> "redirect:$index:${redirect.id}" }) { _, redirect ->
        TickRow(redirect.host.replace(".*", "") + redirect.path.trimEnd('/'), redirect.what, options.isOn(redirect)) { on ->
            store.redirectsOff = if (on) store.redirectsOff - redirect.id else store.redirectsOff + redirect.id
            m.changed()
        }
    }
}

private fun siteGroup(p: Cleaner.Part): String {
    if (p.sites.isEmpty()) return "Every site"
    return when (val first = p.sites.split(' ')[0]) {
        "youtube.com", "youtu.be", "open.spotify.com" -> "YouTube and Spotify"
        "twitter.com" -> "X / Twitter"
        "instagram.com" -> "Instagram"
        "facebook.com" -> "Facebook"
        "tiktok.com" -> "TikTok"
        "reddit.com" -> "Reddit"
        "linkedin.com" -> "LinkedIn"
        "wikipedia.org" -> "Wikipedia"
        "google.*" -> "Google"
        "amazon.*" -> "Amazon"
        "ebay.*" -> "eBay"
        "aliexpress.*" -> "AliExpress"
        "allegro.*" -> "Allegro"
        "olx.*" -> "OLX"
        "temu.*" -> "Temu"
        "shein.*" -> "Shein"
        "etsy.com" -> "Etsy"
        "walmart.*" -> "Walmart"
        "ceneo.pl" -> "Ceneo"
        else -> first
    }
}

@Composable
private fun TrackingGroup(name: String, count: String, open: Boolean, toggle: () -> Unit) {
    Surface(shape = MaterialTheme.shapes.medium, color = MaterialTheme.colorScheme.surfaceContainerLow,
            border = BorderStroke(1.dp, MaterialTheme.colorScheme.outlineVariant)) {
        Row(Modifier.fillMaxWidth().clickable(onClick = toggle, role = Role.Button).padding(12.dp),
            verticalAlignment = Alignment.CenterVertically) {
            Text(name, style = MaterialTheme.typography.titleMedium, modifier = Modifier.weight(1f))
            Text(count, style = MaterialTheme.typography.bodyMedium, color = MaterialTheme.colorScheme.onSurfaceVariant)
            Icon(if (open) Icons.Default.KeyboardArrowUp else Icons.Default.KeyboardArrowDown, if (open) "Close" else "Open")
        }
    }
}

@Composable
fun TickRow(title: String, text: String, on: Boolean, change: (Boolean) -> Unit) {
    Row(Modifier.fillMaxWidth().clickable { change(!on) }, verticalAlignment = Alignment.CenterVertically) {
        Checkbox(checked = on, onCheckedChange = change)
        Column {
            Text(title, fontWeight = FontWeight.SemiBold)
            Text(text, style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
        }
    }
}

// ---- Log -------------------------------------------------------------------------------------------

@Composable
fun ActivityTab(m: Model) {
    var selected by rememberSaveable { mutableStateOf(0) }
    val pages = rememberSaveableStateHolder()
    Column {
        TabRow(
            selectedTabIndex = selected,
            containerColor = MaterialTheme.colorScheme.surfaceContainer,
            indicator = { positions ->
                val tab = positions[selected]
                Box(Modifier.fillMaxSize(), contentAlignment = Alignment.BottomStart) {
                    Box(Modifier.offset(x = tab.left).width(tab.width).height(2.dp).background(MaterialTheme.colorScheme.primary))
                }
            },
        ) {
            Tab(selected = selected == 0, onClick = { selected = 0 }, text = { Text("Link log") })
            Tab(selected = selected == 1, onClick = { selected = 1 }, text = { Text("Statistics") })
        }
        pages.SaveableStateProvider(selected) {
            if (selected == 0) LogTab(m) else StatisticsTab(m)
        }
    }
}

@Composable
private fun StatisticsTab(m: Model) {
    m.tick
    val entries = m.log
    val statistics = remember(entries) { entries?.let(::LogStatistics) }
    var breakdown by rememberSaveable { mutableStateOf(0) }
    LazyColumn(contentPadding = PaddingValues(16.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
        item { PageTitle("Statistics", "From the entries in your link log") }
        if (statistics != null) {
            item { Statistic("Links cleaned", statistics.cleaned, emphasized = true) }
            item {
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.height(IntrinsicSize.Min)) {
                    Statistic("Opened", statistics.opened, Modifier.weight(1f).fillMaxHeight())
                    Statistic("Cleaned before opening", statistics.openedClean, Modifier.weight(1f).fillMaxHeight())
                }
            }
            item {
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.height(IntrinsicSize.Min)) {
                    Statistic("Cleaned copies", statistics.copiedClean, Modifier.weight(1f).fillMaxHeight())
                    Statistic("Links with redirects skipped", statistics.redirected, Modifier.weight(1f).fillMaxHeight())
                }
            }
        }
        if (statistics != null) {
            val rows = when (breakdown) {
                0 -> statistics.trackers
                1 -> statistics.sites
                else -> statistics.sourceApps
            }
            item {
                TabRow(selectedTabIndex = breakdown, containerColor = MaterialTheme.colorScheme.surfaceContainer) {
                    listOf("Trackers", "Sites", "Source apps").forEachIndexed { index, label ->
                        Tab(selected = breakdown == index, onClick = { breakdown = index }, text = { Text(label) })
                    }
                }
            }
            if (rows.isEmpty()) item { Text("No cleaned links in this breakdown.") }
            else {
                item {
                    Row(Modifier.fillMaxWidth().padding(horizontal = 12.dp), horizontalArrangement = Arrangement.SpaceBetween) {
                        Text(listOf("Tracker", "Site", "Source app")[breakdown], style = MaterialTheme.typography.labelMedium)
                        Text("Links affected", style = MaterialTheme.typography.labelMedium)
                    }
                }
                items(rows, key = { "$breakdown:${it.first}" }) { (name, count) ->
                    val label = when {
                        breakdown != 2 -> name
                        name.isEmpty() -> "Unknown source"
                        else -> m.appLabel(name)
                    }
                    Row(Modifier.fillMaxWidth().padding(horizontal = 12.dp), verticalAlignment = Alignment.CenterVertically) {
                        if (breakdown == 2 && name.isNotEmpty()) SmallIcon(visibleAppIcon(m, name))
                        Text(label, Modifier.weight(1f).padding(end = 8.dp), overflow = TextOverflow.Ellipsis, maxLines = 1)
                        Text(java.text.NumberFormat.getIntegerInstance().format(count))
                    }
                    HorizontalDivider()
                }
            }
        }
        item {
            val status = when {
                entries == null -> "Reading link log…"
                m.store.paused -> "LinkPilot is paused. Only existing entries are counted."
                !m.store.logOn -> "Link logging is off. Only existing entries are counted."
                entries.isEmpty() -> "No link activity logged yet."
                else -> null
            }
            if (status != null) Text(status, color = MaterialTheme.colorScheme.onSurfaceVariant)
        }
    }
}

@Composable
private fun Statistic(label: String, count: Int, modifier: Modifier = Modifier, emphasized: Boolean = false) {
    val colors = MaterialTheme.colorScheme
    val surface = if (emphasized) colors.primaryContainer else colors.surfaceContainerLow
    Card(modifier.fillMaxWidth(), colors = CardDefaults.cardColors(containerColor = surface),
         border = BorderStroke(1.dp, colors.outlineVariant)) {
        Column(Modifier.padding(12.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
            Text(java.text.NumberFormat.getIntegerInstance().format(count), style = MaterialTheme.typography.headlineMedium,
                 color = if (emphasized) colors.onPrimaryContainer else colors.onSurface, fontWeight = FontWeight.SemiBold)
            Text(label, style = MaterialTheme.typography.bodyMedium, color = colors.onSurfaceVariant)
        }
    }
}

@Composable
private fun LogTab(m: Model) {
    m.tick
    val ctx = LocalContext.current
    val store = m.store
    val entries = m.log ?: emptyList()   // read by the Model, away from the screen
    var open by rememberSaveable { mutableStateOf<String?>(null) }   // the link shown in full, by its place in the log
    var clearing by remember { mutableStateOf(false) }
    val days = remember(entries) { entries.withIndex().groupBy { it.value.time.take(10) } }   // newest first, as read
    val cats = remember(m.tick) { store.categories }   // for the icon of the browser each link went to

    // Only the rows on screen are drawn, and names and icons were looked up by the Model beforehand,
    // so the newest 300 scroll as smoothly as a few.
    LazyColumn(contentPadding = PaddingValues(16.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
        item { PageTitle("Link log", "Every link, and what happened to it") }
        item {
            SectionCard("Keep a log", "On this phone only, the newest 300 · tap a link for more") {
                SwitchRow("Keep a log of links",
                          when { m.log == null -> "Reading..."; entries.isEmpty() -> "No links yet"; else -> "${entries.size} links" },
                          store.logOn) { store.logOn = it; m.changed() }
                if (m.log != null && entries.isEmpty() && store.logOn)
                    Text("Tap a link in any app - it shows here.", style = MaterialTheme.typography.bodyMedium,
                         color = MaterialTheme.colorScheme.onSurfaceVariant)
                if (entries.isNotEmpty()) TextButton(onClick = { clearing = true }) { Text("Clear log") }
            }
        }
        days.forEach { (day, list) ->
            item(key = "day $day") {
                Text(dayName(day), style = MaterialTheme.typography.titleSmall, color = MaterialTheme.colorScheme.primary,
                     modifier = Modifier.padding(top = 8.dp, start = 4.dp))
            }
            items(list, key = { "link ${it.index}" }) { (index, e) ->
                val id = "$index ${e.time} ${e.opened}"
                LogRow(m, e, cats, open == id) { open = if (open == id) null else id }
            }
        }
    }
    if (clearing) AlertDialog(
        onDismissRequest = { clearing = false },
        title = { Text("Clear the whole log?") },
        text = { Text("All ${entries.size} links are deleted from this phone.") },
        confirmButton = { TextButton(onClick = { store.clearLog(); clearing = false; m.changed() }) { Text("Clear") } },
        dismissButton = { TextButton(onClick = { clearing = false }) { Text("Cancel") } })
}

// "Today", "Yesterday", or "Wed 23 Sep".
private fun dayName(day: String): String {
    val f = SimpleDateFormat("yyyy-MM-dd", Locale.ROOT)
    val today = f.format(Date())
    val yesterday = f.format(Date(System.currentTimeMillis() - 24L * 3600 * 1000))
    return when (day) {
        today -> "Today"
        yesterday -> "Yesterday"
        else -> try { SimpleDateFormat("EEE d MMM", Locale.getDefault()).format(f.parse(day)!!) } catch (_: Exception) { day }
    }
}

// One link: the app it came from, the site, the time, where it went - and, opened, all of it.
@OptIn(ExperimentalLayoutApi::class)
@Composable
fun LogRow(m: Model, e: LogEntry, cats: List<Category>, expanded: Boolean, toggle: () -> Unit) {
    val ctx = LocalContext.current
    val copied = e.openedIn == "(copied)"
    val site = remember(e.opened) { Cleaner.hostOf(e.opened)?.removePrefix("www.") ?: e.opened }
    val rest = remember(e.opened) { e.opened.substringAfter("://").substringAfter('/', "").let { if (it.isEmpty()) "" else "/$it" } }
    val from = if (e.from.isEmpty()) "an unknown app" else m.appLabel(e.from)
    val icon = visibleAppIcon(m, e.from)
    Card(Modifier.fillMaxWidth().clickable(onClick = toggle),
         colors = CardDefaults.cardColors(containerColor = MaterialTheme.colorScheme.surfaceContainerLow)) {
        Column(Modifier.padding(12.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                if (icon != null) Image(icon, null, Modifier.size(32.dp))
                else Box(Modifier.size(32.dp).background(MaterialTheme.colorScheme.secondaryContainer, CircleShape), contentAlignment = Alignment.Center) {
                    Icon(painterResource(R.drawable.ic_t_link), null, Modifier.size(18.dp), tint = MaterialTheme.colorScheme.onSecondaryContainer)
                }
                Spacer(Modifier.width(12.dp))
                Column(Modifier.weight(1f)) {
                    Text(site, style = MaterialTheme.typography.titleMedium, maxLines = 1, overflow = TextOverflow.Ellipsis)
                    if (rest.isNotEmpty()) Text(rest, style = MaterialTheme.typography.bodySmall, maxLines = 1, overflow = TextOverflow.Ellipsis,
                                                color = MaterialTheme.colorScheme.onSurfaceVariant)
                }
                Text(e.time.drop(11), style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
            }
            Row(horizontalArrangement = Arrangement.spacedBy(6.dp), verticalAlignment = Alignment.CenterVertically) {
                val category = if (copied) null else remember(e.openedIn, cats) { cats.firstOrNull { it.name == e.openedIn } }
                if (category != null) {
                    val browser = visibleCategoryIcon(m, category)
                    if (browser != null) Image(browser, null, Modifier.size(20.dp)) else Spacer(Modifier.size(20.dp))
                }
                Tag(if (copied) "Copied" else "→ ${e.openedIn}", MaterialTheme.colorScheme.secondaryContainer, MaterialTheme.colorScheme.onSecondaryContainer)
                if (e.changes.isNotEmpty()) Tag("Cleaned", MaterialTheme.colorScheme.tertiaryContainer, MaterialTheme.colorScheme.onTertiaryContainer)
                Text("from $from", style = MaterialTheme.typography.bodySmall, maxLines = 1, overflow = TextOverflow.Ellipsis,
                     color = MaterialTheme.colorScheme.onSurfaceVariant)
            }
            if (expanded) {
                HorizontalDivider(Modifier.padding(vertical = 4.dp))
                val changed = e.asked != e.opened
                Detail(if (copied) "Copied link" else "Opened link", e.opened)
                if (changed) Detail("Original link", e.asked)
                if (e.changes.isNotEmpty()) Detail("Taken out", e.changes.removePrefix("removed "))
                Detail(if (copied) "What happened" else "Why there", e.why)
                FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    OutlinedButton(onClick = { LinkActivity.reopen(ctx, e, original = false) }) {
                        Text(if (changed) "Open clean link" else "Open link")
                    }
                    if (changed) OutlinedButton(onClick = { LinkActivity.reopen(ctx, e, original = true) }) {
                        Text("Open original once")
                    }
                    OutlinedButton(onClick = {
                        ctx.getSystemService(ClipboardManager::class.java).setPrimaryClip(ClipData.newPlainText("link", e.opened))
                        Toast.makeText(ctx, "Link copied", Toast.LENGTH_SHORT).show()
                    }) { Text(if (changed) "Copy clean link" else "Copy link") }
                }
            }
        }
    }
}

@Composable
private fun Tag(text: String, back: androidx.compose.ui.graphics.Color, ink: androidx.compose.ui.graphics.Color) {
    Text(text, style = MaterialTheme.typography.labelMedium, color = ink, maxLines = 1,
         modifier = Modifier.background(back, RoundedCornerShape(8.dp)).padding(horizontal = 8.dp, vertical = 3.dp))
}

@Composable
private fun Detail(label: String, text: String) {
    Column {
        Text(label, style = MaterialTheme.typography.labelMedium, color = MaterialTheme.colorScheme.primary)
        Text(text, style = MaterialTheme.typography.bodyMedium)
    }
}
