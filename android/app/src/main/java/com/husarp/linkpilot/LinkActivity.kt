package com.husarp.linkpilot

import android.app.Activity
import android.app.AlertDialog
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.net.Uri
import android.os.Bundle
import android.widget.Toast

// Every link, while LinkPilot is the default browser: cleaned, sent by the rules or to the live
// category's browser, written in the link log - and nothing shows. Only if there is no browser to
// send it to (no category yet, or its browser was uninstalled) is a list of browsers shown.
// In the work profile it only passes the link on, to the copy in the personal profile (Profiles.kt).
open class LinkActivity : Activity() {
    protected open val openOriginal = false

    companion object {
        fun reopen(ctx: Context, entry: LogEntry, original: Boolean) {
            val asked = if (original) entry.asked else entry.opened
            val store = Store(ctx)
            val default = Browsers.isDefault(ctx)
            val supplied = if (default || store.paused || original) Cleaner.Result(asked, "")
                           else Cleaner.apply(asked, store.cleanOptions())
            val view = Intent(Intent.ACTION_VIEW, Uri.parse(supplied.url)).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
            if (default) view.setClass(ctx, if (original) OpenOriginalActivity::class.java else LinkActivity::class.java)
            val externalHandler = if (!default && original) Browsers.externalHandler(ctx, view) else null
            val launch = if (!default && original && externalHandler == null) {
                Intent.createChooser(view, "Open original link")
                    .putExtra(Intent.EXTRA_EXCLUDE_COMPONENTS, arrayOf(ComponentName(ctx, LinkActivity::class.java)))
                    .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
            } else view
            try {
                ctx.startActivity(launch)
                if (externalHandler != null)
                    store.addLog("", Browsers.label(ctx, externalHandler), "opened original once via Android", asked, asked, "")
                if (supplied.changes.isNotEmpty() && !store.quietCleaning)
                    Toast.makeText(ctx, R.string.link_cleaned, Toast.LENGTH_SHORT).show()
            } catch (_: Exception) {
                Toast.makeText(ctx, "No browser could open this link", Toast.LENGTH_SHORT).show()
            }
        }
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        val asked = intent?.dataString
        if (asked == null || openOriginal && !Cleaner.isWebLink(asked)) { finish(); return }

        val store = Store(this)
        // Android says which app sent the link: android-app://org.thoughtcrime.securesms
        val referred = referrer?.takeIf { it.scheme == "android-app" }?.host?.takeIf { it != packageName }
        // A link tapped in a work app, passed here by LinkPilot in the work profile: its serial number
        val workProfile = intent.getLongExtra(Profiles.FROM_PROFILE, -1).takeIf { it >= 0 && !Profiles.isWorkCopy(this) }
        if (store.paused) {
            val workUser = workProfile?.let { Profiles.user(this, it) }
            if (workUser == null || !Profiles.open(this, workUser, null, asked)) Browsers.openUnchanged(this, asked)
            finish()
            return
        }
        // In the work profile: the copy in the personal profile decides, if it can be reached
        if (!openOriginal && workProfile == null) Profiles.relayTarget(this)?.let { personal ->
            if (Profiles.relay(this, personal, asked, referred)) { finish(); return }
        }
        val from = if (workProfile != null) intent.getStringExtra(Profiles.FROM_APP) else referred
        val fromKey = from?.let { Profiles.appKey(it, workProfile) } ?: ""
        if (fromKey.isNotEmpty()) store.rememberApp(fromKey)

        val plan = Router.plan(this, store, asked, from, workProfile)
        val destination = if (openOriginal) Cleaner.Result(asked, "") else plan.cleaned
        val target = plan.choice.category
        if (target != null && open(target, destination.url)) {
            logAndNotify(store, fromKey, target.name, plan.choice.why, asked, destination)
            finish()
            return
        }
        ask(store, fromKey, asked, destination)
    }

    // A browser in the work profile gets the link through LinkPilot over there (Profiles.kt).
    private fun open(c: Category, url: String): Boolean {
        val user = c.profile?.let { Profiles.user(this, it) }
        return if (c.profile != null) user != null && Profiles.open(this, user, c.pkg, url) else open(c.pkg, url)
    }

    private fun open(pkg: String, url: String): Boolean = try {
        startActivity(Intent(Intent.ACTION_VIEW, Uri.parse(url)).setPackage(pkg)
            .addCategory(Intent.CATEGORY_BROWSABLE).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
        true
    } catch (_: Exception) {
        false
    }

    // The full list of changes is in the link log.
    private fun logAndNotify(store: Store, from: String, browser: String, why: String, asked: String, result: Cleaner.Result) {
        val reason = if (openOriginal) "$why · opened original once" else why
        store.addLog(from, browser, reason, asked, result.url, result.changes)
        if (result.changes.isNotEmpty() && !store.quietCleaning)
            Toast.makeText(applicationContext, R.string.link_cleaned, Toast.LENGTH_SHORT).show()
    }

    private fun ask(store: Store, from: String, asked: String, cleaned: Cleaner.Result) {
        val browsers = Browsers.all(this)
        if (browsers.isEmpty()) { finish(); return }
        AlertDialog.Builder(this, store.browserDialogTheme(resources.configuration))
            .setTitle("Open in browser")
            .setItems(browsers.map { it.label }.toTypedArray()) { _, i ->
                if (open(browsers[i].pkg, cleaned.url)) {
                    logAndNotify(store, from, browsers[i].label, "chosen - no category to send it to", asked, cleaned)
                }
            }
            .setOnDismissListener { finish() }
            .show()
    }
}

// Only the app's own Link log can request an unmodified open.
class OpenOriginalActivity : LinkActivity() {
    override val openOriginal = true
}
