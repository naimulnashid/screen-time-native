package com.naimul.screentime

import android.Manifest
import android.app.Activity
import android.app.AlertDialog
import android.app.NotificationManager
import android.content.Intent
import android.content.pm.PackageManager
import android.graphics.drawable.ColorDrawable
import android.os.Build
import android.os.Bundle
import android.provider.Settings
import android.text.InputType
import android.text.format.DateUtils
import android.view.Gravity
import android.view.View
import android.view.ViewGroup.LayoutParams.MATCH_PARENT
import android.view.ViewGroup.LayoutParams.WRAP_CONTENT
import android.view.ViewTreeObserver
import android.view.WindowInsets
import android.view.WindowInsetsController
import android.view.WindowManager
import android.view.inputmethod.InputMethodManager
import android.widget.EditText
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.Switch
import android.widget.TextView
import android.widget.Toast
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

/**
 * The whole UI: whether it is working, where to send, and how often.
 *
 * Built in code rather than XML, and on the framework theme rather than
 * AppCompat or Material Components, because the app has no dependencies at
 * all -- see the note in build.gradle.kts. The look lives in Ui.kt, shared in
 * design with the sibling Data Usage Reporter.
 *
 * Laid out in the order a person asks the questions: is it working (the
 * status card), is anything missing (permissions), where does it send
 * (your PC, cloud inbox), how often (background sync), and the one rare
 * repair (full resync) last.
 */
class MainActivity : Activity() {

    private lateinit var prefs: Prefs
    private lateinit var ui: Ui

    private lateinit var content: LinearLayout
    private lateinit var scroll: ScrollView
    private lateinit var urlField: EditText
    private lateinit var tokenField: EditText

    // Status card
    private lateinit var statusDot: View
    private lateinit var statusTitle: TextView
    private lateinit var statusDetail: TextView
    private lateinit var statThrough: TextView
    private lateinit var statSendsTo: TextView
    private lateinit var statSchedule: TextView
    private lateinit var statReach: TextView
    private lateinit var mainButton: TextView

    // Your PC: folded to its title once the inbox makes it a setup detail
    private lateinit var pcCard: Ui.Card
    private lateinit var pcToggle: TextView
    private lateinit var pcError: TextView
    private lateinit var testButton: TextView
    private var pcOpen = false

    // Cards whose contents change with state
    private lateinit var permissions: Ui.Card
    private lateinit var inboxBadge: TextView
    private lateinit var inboxText: TextView
    private lateinit var inboxError: TextView
    private lateinit var inboxActions: LinearLayout

    private val chips = mutableMapOf<Int, TextView>()
    private lateinit var meteredSwitch: Switch

    private lateinit var statusScrim: View

    private var syncing = false

    /** A request to the PC in flight: one at a time, so quick taps cannot race each other's settings. */
    private enum class Asking { TEST, SETUP }
    private var asking: Asking? = null

    /** What stands between this phone and a sync, in the order it has to be done. */
    private enum class Step { ACCESS, PC, SYNC }

    private fun step(): Step = when {
        !SyncRunner.hasUsageAccess(this) -> Step.ACCESS
        !prefs.isConfigured -> Step.PC
        else -> Step.SYNC
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        prefs = Prefs(this)
        Palette.light = prefs.lightTheme
        setTheme(themeRes())
        super.onCreate(savedInstanceState)
        ui = Ui(this)
        build()

        // For the stale-sync warning (SyncWatchdog). Android 13+ asks once;
        // a refusal is shown in the permissions card rather than asked again.
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU &&
            checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED &&
            savedInstanceState == null
        ) {
            requestPermissions(arrayOf(Manifest.permission.POST_NOTIFICATIONS), REQ_NOTIFY)
        }
    }

    private fun themeRes() = if (Palette.light) R.style.Theme_Reporter_Light else R.style.Theme_Reporter

    /**
     * Dark to light or back, by building the screen again in place.
     *
     * Not `recreate()`: that drops an address or token typed but not saved, and
     * the new activity would not know a sync or a test is still running.
     */
    private fun switchTheme() {
        prefs.lightTheme = !prefs.lightTheme
        Palette.light = prefs.lightTheme
        setTheme(themeRes())
        // Android 12+ draws the launch screen before any of this code runs, and
        // remembers this for it.
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) splashScreen.setSplashScreenTheme(themeRes())

        val address = urlField.text.toString()
        val token = tokenField.text.toString()
        val pcFailure = pcError.text.toString()
        val inboxFailure = inboxError.text.toString()
        val at = scroll.scrollY
        build()
        urlField.setText(address)
        tokenField.setText(token)
        ui.say(pcError, pcFailure)
        ui.say(inboxError, inboxFailure)
        refreshStatus()
        // A ScrollView cannot scroll before it is laid out.
        scroll.viewTreeObserver.addOnPreDrawListener(object : ViewTreeObserver.OnPreDrawListener {
            override fun onPreDraw(): Boolean {
                scroll.viewTreeObserver.removeOnPreDrawListener(this)
                scroll.scrollTo(0, at)
                return true
            }
        })
    }

    /** The whole screen, in the current theme. [refreshStatus] fills it in. */
    private fun build() {
        content = ui.column().apply { setPadding(ui.dp(16), ui.dp(16), ui.dp(16), ui.dp(16)) }

        content.addView(header())
        content.addView(statusCard())
        permissions = ui.card("Permissions")
        content.addView(permissions.view)
        pcCard = connectionCard()
        content.addView(pcCard.view)
        content.addView(inboxCard())
        content.addView(scheduleCard())
        content.addView(repairCard())

        scroll = ScrollView(this).apply {
            setBackgroundColor(Palette.BG)
            isFillViewport = true
            addView(content)
        }
        // Content scrolls under a transparent status bar, so the bar gets a
        // scrim of its own; sized to the inset in drawEdgeToEdge.
        statusScrim = View(this).apply { setBackgroundColor(Palette.SCRIM) }
        setContentView(
            android.widget.FrameLayout(this).apply {
                addView(scroll)
                addView(statusScrim, android.widget.FrameLayout.LayoutParams(MATCH_PARENT, 0))
            },
        )
        window.setBackgroundDrawable(ColorDrawable(Palette.BG))
        drawEdgeToEdge(scroll)
    }

    override fun onResume() {
        super.onResume()
        // An install updated from 1.1 has a sync job but no watchdog until
        // something books it; this is a no-op once it is booked.
        if (prefs.isConfigured) SyncWatchdog.schedule(this)
        refreshStatus()
    }

    override fun onRequestPermissionsResult(requestCode: Int, permissions: Array<out String>, grantResults: IntArray) {
        super.onRequestPermissionsResult(requestCode, permissions, grantResults)
        refreshStatus()
    }

    /**
     * Draw under the status and navigation bars and pad the content by them.
     *
     * targetSdk 36 makes this the only behaviour on Android 15 and later, so
     * it is done on every version to look the same everywhere -- and the
     * padding has to come from the insets, or the title sits under the clock.
     * The keyboard is part of the bottom inset, so a focused field scrolls
     * clear of it. The bars' own icons are dark on the light theme.
     */
    private fun drawEdgeToEdge(scroll: ScrollView) {
        window.setSoftInputMode(WindowManager.LayoutParams.SOFT_INPUT_ADJUST_RESIZE)
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
            window.setDecorFitsSystemWindows(false)
            val darkIcons = WindowInsetsController.APPEARANCE_LIGHT_STATUS_BARS or
                WindowInsetsController.APPEARANCE_LIGHT_NAVIGATION_BARS
            window.insetsController?.setSystemBarsAppearance(if (Palette.light) darkIcons else 0, darkIcons)
        } else {
            @Suppress("DEPRECATION")
            val darkIcons = View.SYSTEM_UI_FLAG_LIGHT_STATUS_BAR or View.SYSTEM_UI_FLAG_LIGHT_NAVIGATION_BAR
            @Suppress("DEPRECATION")
            window.decorView.systemUiVisibility = View.SYSTEM_UI_FLAG_LAYOUT_STABLE or
                View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN or View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION or
                (if (Palette.light) darkIcons else 0)
        }
        val pad = ui.dp(16)
        scroll.setOnApplyWindowInsetsListener { _, insets ->
            val top: Int
            val bottom: Int
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
                val bars = insets.getInsets(WindowInsets.Type.systemBars() or WindowInsets.Type.ime())
                top = bars.top
                bottom = bars.bottom
            } else {
                @Suppress("DEPRECATION")
                top = insets.systemWindowInsetTop
                @Suppress("DEPRECATION")
                bottom = insets.systemWindowInsetBottom
            }
            content.setPadding(pad, pad + top, pad, pad + bottom)
            statusScrim.layoutParams = statusScrim.layoutParams.apply { height = top }
            insets
        }
    }

    /* ---------------------------------------------------------- sections */

    private fun header(): View = ui.row().apply {
        setPadding(ui.dp(4), ui.dp(4), 0, ui.dp(2))
        addView(ui.heading(getString(R.string.app_name), 24f), LinearLayout.LayoutParams(0, WRAP_CONTENT, 1f))
        // The icon is the theme now showing, as on the PC: moon in dark, sun in light.
        addView(
            ui.iconButton(
                if (Palette.light) R.drawable.ic_sun else R.drawable.ic_moon,
                if (Palette.light) "Switch to dark theme" else "Switch to light theme",
            ) { switchTheme() },
        )
    }

    private fun statusCard(): View {
        val card = ui.column().apply {
            background = ui.rounded(Palette.CARD, 22, 1, Palette.CARD_BORDER)
            setPadding(ui.dp(20), ui.dp(20), ui.dp(20), ui.dp(20))
            layoutParams = LinearLayout.LayoutParams(MATCH_PARENT, WRAP_CONTENT).apply { topMargin = ui.dp(10) }
        }

        val headline = ui.row()
        statusDot = ui.dot(Palette.TEXT_FAINT)
        headline.addView(statusDot, LinearLayout.LayoutParams(ui.dp(12), ui.dp(12)).apply { rightMargin = ui.dp(12) })
        statusTitle = ui.text("", 22f, Palette.TEXT, bold = true)
        headline.addView(statusTitle, LinearLayout.LayoutParams(0, WRAP_CONTENT, 1f))
        card.addView(headline)

        statusDetail = ui.text("", 14f, Palette.TEXT_DIM).apply { setPadding(0, ui.dp(8), 0, 0) }
        card.addView(statusDetail)

        card.addView(ui.divider())
        val (through, throughValue) = ui.stat("Data through")
        val (sendsTo, sendsToValue) = ui.stat("Sends to")
        val (schedule, scheduleValue) = ui.stat("Background")
        // How far back queryEvents reaches on THIS phone: how long unsent
        // history survives, and so how long the phone can go without a sync.
        val (reach, reachValue) = ui.stat("Phone keeps")
        statThrough = throughValue
        statSendsTo = sendsToValue
        statSchedule = scheduleValue
        statReach = reachValue
        card.addView(pair(through, sendsTo))
        card.addView(ui.gap(14))
        card.addView(pair(schedule, reach))

        // The next thing to do: a missing step until there is none, then Sync now.
        mainButton = ui.button("Sync now", Ui.Kind.PRIMARY) { nextStep() }.apply {
            (layoutParams as LinearLayout.LayoutParams).topMargin = ui.dp(20)
        }
        card.addView(mainButton)
        return card
    }

    private fun pair(a: View, b: View): View = ui.row().apply {
        gravity = Gravity.TOP
        addView(a, LinearLayout.LayoutParams(0, WRAP_CONTENT, 1f).apply { rightMargin = ui.dp(12) })
        addView(b, LinearLayout.LayoutParams(0, WRAP_CONTENT, 1f))
    }

    private fun connectionCard(): Ui.Card {
        val card = ui.card("Your PC")
        val body = card.body
        pcToggle = ui.text("Edit", 13.5f, Palette.ACCENT, bold = true).apply {
            gravity = Gravity.CENTER
            minHeight = ui.dp(48)
            setPadding(ui.dp(14), 0, ui.dp(14), 0)
            isClickable = true
            isFocusable = true
            setOnClickListener {
                pcOpen = !pcOpen
                refreshStatus()
            }
        }
        titleRow(card, pcToggle).apply {
            // The toggle's touch area hangs over the card's padding, so the
            // title keeps the height the other cards give theirs.
            (pcToggle.layoutParams as LinearLayout.LayoutParams).setMargins(0, -ui.dp(12), -ui.dp(14), -ui.dp(12))
            clipChildren = false
        }

        val urlLabel = ui.fieldLabel("Address").apply { setPadding(0, 0, 0, ui.dp(6)) }
        body.addView(urlLabel)
        // The CLASS is required: a variation on its own is not a valid input
        // type, and the keyboard never got its URL layout.
        urlField = ui.field("http://192.168.x.y:7844", InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_VARIATION_URI)
            .apply { setText(prefs.serverUrl) }
        urlLabel.labelFor = urlField.id
        body.addView(urlField)

        val tokenLabel = ui.fieldLabel("Token")
        body.addView(tokenLabel)
        val (tokenBox, token) = ui.secretField("From Add a phone on the PC")
        tokenField = token.apply { setText(prefs.token) }
        tokenLabel.labelFor = tokenField.id
        body.addView(tokenBox)

        testButton = ui.button("Save and test connection") { saveAndTest() }.apply {
            (layoutParams as LinearLayout.LayoutParams).topMargin = ui.dp(16)
        }
        body.addView(testButton)
        pcError = ui.error()
        body.addView(pcError)
        return card
    }

    /** Puts something at the end of a card's title line. */
    private fun titleRow(card: Ui.Card, end: View): LinearLayout {
        val title = card.view.getChildAt(0)
        card.view.removeViewAt(0)
        return ui.row().apply {
            addView(title, LinearLayout.LayoutParams(0, WRAP_CONTENT, 1f))
            addView(end)
            card.view.addView(this, 0)
        }
    }

    /*
      The cloud inbox. Once on, uploads go to a fixed https address that works
      from any network and while the PC is off, sealed to a key only the PC
      holds. The PC's address is then only used to set it up: the inbox
      address and the key both come from the PC, over the LAN, in one tap.
    */
    private fun inboxCard(): View {
        val card = ui.card("Cloud inbox")
        inboxBadge = ui.badge("", Palette.TEXT, Palette.INPUT)
        titleRow(card, inboxBadge)

        inboxText = ui.text("", 13.5f, Palette.TEXT_DIM)
        card.body.addView(inboxText)
        inboxActions = ui.column()
        card.body.addView(inboxActions)
        inboxError = ui.error()
        card.body.addView(inboxError)
        return card.view
    }

    private fun scheduleCard(): View {
        // Android batches and throttles background work, so the interval is a
        // request; the status card shows what the system accepted.
        val card = ui.card("Background sync")
        val chipRow = ui.row()
        for ((i, h) in Prefs.HOUR_CHOICES.withIndex()) {
            val chip = ui.text(if (h == 24) "Daily" else "${h}h", 14f, Palette.TEXT, bold = true).apply {
                gravity = Gravity.CENTER
                setPadding(0, ui.dp(10), 0, ui.dp(10))
                isClickable = true
                contentDescription = if (h == 24) "Sync daily" else "Sync every $h hours"
                setOnClickListener {
                    prefs.syncHours = h
                    // Re-registering with the same job id replaces the old
                    // one, which is what makes a change take effect at all.
                    SyncJobService.schedule(this@MainActivity)
                    refreshStatus()
                }
            }
            chips[h] = chip
            chipRow.addView(
                chip,
                LinearLayout.LayoutParams(0, WRAP_CONTENT, 1f).apply { if (i > 0) leftMargin = ui.dp(8) },
            )
        }
        card.body.addView(chipRow)

        card.body.addView(ui.divider())
        val meteredRow = ui.row()
        // Off by default: the phone is on Wi-Fi most days, though the margin
        // here is thinner than the sibling's -- daily detail survives ~10 days.
        val meteredLabel = ui.text("Also on mobile data", 15f, Palette.TEXT, bold = true)
        meteredRow.addView(meteredLabel, LinearLayout.LayoutParams(0, WRAP_CONTENT, 1f).apply { rightMargin = ui.dp(12) })
        meteredSwitch = ui.switch(prefs.allowMetered).apply {
            contentDescription = "Also sync on mobile data"
            setOnCheckedChangeListener { _, checked ->
                if (checked == prefs.allowMetered) return@setOnCheckedChangeListener
                prefs.allowMetered = checked
                SyncJobService.schedule(this@MainActivity)
                refreshStatus()
                if (checked) toast("A first sync backfills everything Android holds.")
            }
        }
        meteredRow.addView(meteredSwitch)
        card.body.addView(meteredRow)
        return card.view
    }

    private fun repairCard(): View {
        val card = ui.card("Full resync")
        card.body.addView(
            ui.button("Re-send everything", Ui.Kind.SECONDARY) { confirmFullResync() }.apply {
                (layoutParams as LinearLayout.LayoutParams).topMargin = 0
            },
        )
        card.body.addView(
            ui.text("Version ${BuildConfig.VERSION_NAME} · Phone id ${prefs.deviceId.take(8)}", 12.5f, Palette.TEXT_FAINT).apply {
                setPadding(0, ui.dp(12), 0, 0)
            },
        )
        return card.view
    }

    /* ------------------------------------------------------------ actions */

    private fun save() {
        prefs.serverUrl = urlField.text.toString()
        prefs.token = tokenField.text.toString()
        if (prefs.isConfigured) SyncJobService.schedule(this)
    }

    /** The status card's button: the first missing step, or a sync. */
    private fun nextStep() {
        save()
        when (step()) {
            // Cannot be granted by a runtime prompt; it is a Settings toggle.
            Step.ACCESS -> startActivity(Intent(Settings.ACTION_USAGE_ACCESS_SETTINGS))
            Step.PC -> askForPc()
            Step.SYNC -> syncNow()
        }
    }

    /** Opens Your PC on the first field still empty, with the keyboard up. */
    private fun askForPc() {
        pcOpen = true
        refreshStatus()
        val field = if (prefs.serverUrl.isEmpty()) urlField else tokenField
        field.requestFocus()
        field.post {
            scroll.smoothScrollTo(0, pcCard.view.top)
            getSystemService(InputMethodManager::class.java).showSoftInput(field, 0)
        }
    }

    private fun setUpInbox() {
        if (asking != null || syncing) return
        save()
        ui.say(pcError, "")
        ui.say(inboxError, "")
        if (prefs.serverUrl.isEmpty() || prefs.token.isEmpty()) {
            ui.say(inboxError, "Enter the PC's address and token first. The phone must be on the same network as the PC.")
            askForPc()
            return
        }
        asking = Asking.SETUP
        refreshStatus()
        Thread {
            var failure = ""
            val message = try {
                val setup = Uploader(prefs).fetchInboxSetup()
                // Computed here from the key itself and compared with the
                // PC's, so a key garbled in transit is never saved.
                val fp = Sealer.fingerprint(setup.publicKey)
                check(fp == setup.fingerprint) { "The PC key arrived damaged. Try again." }
                prefs.inboxUrl = setup.url
                prefs.inboxKey = setup.publicKey
                SyncJobService.schedule(this)
                SyncWatchdog.schedule(this)
                val test = Uploader(prefs).test()
                if (!test.ok) failure = "Cloud inbox saved, but the test failed: ${test.message}"
                "Cloud inbox on. PC key $fp"
            } catch (e: Exception) {
                failure = e.message ?: e.javaClass.simpleName
                ""
            }
            runOnUiThread {
                asking = null
                // A failure stays in the card until the next try; a toast is gone before it is read.
                ui.say(inboxError, failure)
                if (failure.isEmpty()) {
                    pcOpen = false
                    toast(message)
                }
                refreshStatus()
            }
        }.start()
    }

    private fun confirmTurnOffInbox() {
        AlertDialog.Builder(this)
            .setTitle("Turn off the cloud inbox?")
            .setMessage("Uploads will go to the PC's address again.")
            .setPositiveButton("Turn off") { _, _ ->
                prefs.inboxUrl = ""
                prefs.inboxKey = ""
                toast("Cloud inbox off")
                refreshStatus()
            }
            .setNegativeButton("Cancel", null)
            .show()
            .let(ui::dress)
    }

    private fun saveAndTest() {
        if (asking != null || syncing) return
        save()
        ui.say(pcError, "")
        if (!prefs.isConfigured) {
            ui.say(pcError, "Enter the address and the token first.")
            return
        }
        asking = Asking.TEST
        refreshStatus()
        Thread {
            val result = try {
                Uploader(prefs).test()
            } catch (e: Exception) {
                Uploader.Result(false, e.message ?: "failed", null)
            }
            runOnUiThread {
                asking = null
                if (result.ok) toast("Connected") else ui.say(pcError, result.message)
                refreshStatus()
            }
        }.start()
    }

    private fun syncNow() {
        if (syncing || asking != null) return
        save()
        // Run without a step it needs, a sync stores a failure that the status
        // card goes on showing after the setup is finished.
        if (step() != Step.SYNC) {
            nextStep()
            return
        }
        syncing = true
        refreshStatus()
        Thread {
            val outcome = SyncRunner(applicationContext).runOnce()
            runOnUiThread {
                syncing = false
                toast(outcome.message)
                refreshStatus()
            }
        }.start()
    }

    /**
     * Forget the watermark and re-send every bucket Android still holds.
     *
     * Needed whenever the SERVER's copy is not what the phone assumes: the
     * database restored from backup, rows deleted, or a bug fixed in how
     * sessions are reconstructed, where corrected figures only reach the server
     * if the history is sent again. The server's MAX() upsert makes this safe
     * to press at any time: nothing is duplicated, and a corrected larger value
     * replaces a smaller one.
     *
     * It cannot recover what Android has already evicted, which for per-day
     * detail is about ten days. `safeThrough` is left alone: the stale-sync
     * warning measures from it, and a resync loses nothing.
     */
    private fun confirmFullResync() {
        AlertDialog.Builder(this)
            .setTitle("Re-send everything?")
            .setMessage("Everything Android still holds, about ten days.")
            .setPositiveButton("Re-send") { _, _ ->
                prefs.clearSyncedThrough()
                syncNow()
            }
            .setNegativeButton("Cancel", null)
            .show()
            .let(ui::dress)
    }

    /* ------------------------------------------------------------- state */

    private fun refreshStatus() {
        val usageAccess = SyncRunner.hasUsageAccess(this)
        val alerts = getSystemService(NotificationManager::class.java).areNotificationsEnabled()
        val fmt = SimpleDateFormat("d MMM, HH:mm", Locale.getDefault())

        /* The headline: one answer to "is it working?" */
        val synced = prefs.safeThrough
        val lastFailed = prefs.lastResult.startsWith("Failed")
        val staleness = SyncWatchdog.staleness(this)
        val stale = prefs.isConfigured && synced > 0 && staleness.stale
        val (color, title, detail) = when {
            syncing -> Triple(Palette.ACCENT, "Syncing…", "")
            !prefs.isConfigured -> Triple(Palette.TEXT_FAINT, "Not set up yet", "")
            !usageAccess -> Triple(Palette.BAD, "Usage access is off", "")
            // Android is about to evict history that was never sent.
            stale -> Triple(Palette.BAD, "Not synced for ${SyncWatchdog.hours(staleness.ageMs)}", "")
            // The one detail worth showing: what went wrong.
            lastFailed -> Triple(Palette.BAD, "Last sync failed", prefs.lastResult.removePrefix("Failed - "))
            synced == 0L -> Triple(Palette.WARN, "No sync yet", "")
            System.currentTimeMillis() - synced > STALE_MS -> Triple(Palette.WARN, "Synced ${relative(synced)}", "")
            else -> Triple(Palette.ACCENT, "Synced ${relative(synced)}", "")
        }
        (statusDot.background as android.graphics.drawable.GradientDrawable).setColor(color)
        statusTitle.text = title
        statusDetail.text = detail
        statusDetail.visibility = if (detail.isEmpty()) View.GONE else View.VISIBLE

        statThrough.text = if (prefs.syncedThrough > 0) fmt.format(Date(prefs.syncedThrough)) else "Nothing yet"
        statSendsTo.text = when {
            prefs.usesInbox -> "Cloud inbox"
            prefs.serverUrl.isNotEmpty() -> "PC, on this network"
            else -> "Not set"
        }
        statSchedule.text = scheduleText()
        statReach.text = if (prefs.eventReachSpanMs > 0) {
            String.format(Locale.getDefault(), "%.1f days", prefs.eventReachSpanMs / DAY_MS.toDouble())
        } else {
            "Not measured"
        }
        mainButton.text = when {
            syncing -> "Syncing…"
            !usageAccess -> "Grant usage access"
            !prefs.isConfigured -> "Connect to your PC"
            else -> "Sync now"
        }
        ui.enable(mainButton, !syncing && asking == null)

        /* Your PC: needed only to set the inbox up, so folded once it is. */
        val folded = prefs.usesInbox && !pcOpen
        pcCard.body.visibility = if (folded) View.GONE else View.VISIBLE
        pcToggle.visibility = if (prefs.usesInbox) View.VISIBLE else View.GONE
        pcToggle.text = if (folded) "Edit" else "Hide"
        pcToggle.contentDescription = if (folded) "Edit your PC's address and token" else "Hide your PC's address and token"
        testButton.text = if (asking == Asking.TEST) "Testing…" else "Save and test connection"
        ui.enable(testButton, asking == null && !syncing)

        /* Permissions: shown only while something is missing, with the fix. */
        permissions.body.removeAllViews()
        permissions.view.visibility = if (usageAccess && alerts) View.GONE else View.VISIBLE
        permissions.body.addView(
            ui.statusRow(
                if (usageAccess) Palette.ACCENT else Palette.BAD,
                "Usage access",
                // The status card's button is the one that grants it.
                if (usageAccess) "" else "Required",
            ),
        )
        // Without notifications the stale-sync warning is dropped silently,
        // and the whole point of it is that nothing else would say so.
        permissions.body.addView(
            ui.statusRow(
                if (alerts) Palette.ACCENT else Palette.WARN,
                "Sync alerts",
                if (alerts) "" else "Off",
                if (alerts || Build.VERSION.SDK_INT < Build.VERSION_CODES.TIRAMISU) null
                else ui.smallButton("Allow") {
                    requestPermissions(arrayOf(Manifest.permission.POST_NOTIFICATIONS), REQ_NOTIFY)
                },
            ),
        )

        refreshInbox()

        /* Schedule */
        for ((h, chip) in chips) {
            val on = h == prefs.syncHours
            chip.isSelected = on
            chip.setTextColor(if (on) Palette.ON_ACCENT else Palette.TEXT_DIM)
            chip.background = if (on) ui.rounded(Palette.ACCENT, 12)
            else ui.rounded(Palette.INPUT, 12, 1, Palette.INPUT_BORDER)
        }
        if (meteredSwitch.isChecked != prefs.allowMetered) meteredSwitch.isChecked = prefs.allowMetered
    }

    private fun refreshInbox() {
        inboxActions.removeAllViews()
        if (prefs.usesInbox) {
            inboxBadge.text = "On"
            inboxBadge.setTextColor(Palette.ACCENT_BRIGHT)
            inboxBadge.background = ui.rounded(Palette.ACCENT_DIM, 999)
            inboxText.text = "PC key ${Sealer.fingerprint(prefs.inboxKey)}"
            inboxActions.addView(ui.button(if (asking == Asking.SETUP) "Asking the PC…" else "Set up again", Ui.Kind.SECONDARY) { setUpInbox() })
            inboxActions.addView(
                ui.button("Turn off", Ui.Kind.DANGER) { confirmTurnOffInbox() }.apply {
                    (layoutParams as LinearLayout.LayoutParams).topMargin = ui.dp(4)
                },
            )
        } else {
            inboxBadge.text = "Off"
            inboxBadge.setTextColor(Palette.TEXT_DIM)
            inboxBadge.background = ui.rounded(Palette.INPUT, 999)
            inboxText.text = "Sync from anywhere, even with the PC off."
            inboxActions.addView(ui.button(if (asking == Asking.SETUP) "Asking the PC…" else "Set up from the PC", Ui.Kind.SECONDARY) { setUpInbox() })
        }
        for (i in 0 until inboxActions.childCount) ui.enable(inboxActions.getChildAt(i), asking == null && !syncing)
    }

    /** What the system accepted, not what was asked for. */
    private fun scheduleText(): String {
        if (!SyncJobService.isScheduled(this)) return "Not scheduled"
        // Android clamps a periodic job's interval by its own flex rules and
        // by the app's standby bucket, so only the accepted value is true.
        val hours = SyncJobService.scheduledIntervalMs(this)?.let { it / 3_600_000.0 }
            ?: prefs.syncHours.toDouble()
        val every = if (hours == hours.toLong().toDouble()) "${hours.toLong()}h"
        else String.format(Locale.getDefault(), "%.1fh", hours)
        return "Every $every · ${if (prefs.allowMetered) "any network" else "Wi-Fi only"}"
    }

    private fun relative(at: Long): String =
        DateUtils.getRelativeTimeSpanString(at, System.currentTimeMillis(), DateUtils.MINUTE_IN_MILLIS).toString()
            .let { if (it == "0 minutes ago" || it == "In 0 minutes") "just now" else it }

    private fun toast(message: String) {
        Toast.makeText(this, message, Toast.LENGTH_LONG).show()
    }

    private companion object {
        const val REQ_NOTIFY = 1

        /** Amber after three days without a sync; red is the watchdog's limit. */
        const val STALE_MS = 72L * 60 * 60 * 1000
        const val DAY_MS = 24L * 60 * 60 * 1000
    }
}
