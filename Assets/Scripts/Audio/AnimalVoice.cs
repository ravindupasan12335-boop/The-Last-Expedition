using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The animals' sounds (Resources/Audio/Animals/...). Added to every animal by itself when a scene loads.
///
///   Deer       idle barks / silly sounds; cries + silly sounds when it runs from you; cry when hurt; slowed-down cry when it dies
///   Capybara   idle sounds only
///   Crab       scuttling only while it moves; a click when hurt or killed
///   Frog       quiet double croaks now and then (swamp ambience already has frogs); croaks when hurt / killed
///   Fish       a splash-squeak when hurt or killed
///   Birds      wings flapping away when they get scared off (the sound flies away with the bird)
///   Crocodile  idle growls now and then; its own sounds for attacks and for being hit; a slowed-down growl when it dies
///   Leopard    idle sounds while wandering, a hunting loop while it is after you, a snarl on every attack (they overlap),
///              a yelp when hit
///   Snake      silent from far away (an ambush). Rattles only when you get quite close, stops rattling and hisses
///              when it rears up, strike sounds on every bite, a pained sound or a very fast hiss when hit
///
/// Hooks in the AI scripts (one line each): AnimalVoice.Flee(this) (PreyAI), AnimalVoice.Hunting(this, on) and
/// AnimalVoice.Attack(this) (LeopardAI / AlligatorAI), AnimalVoice.Hurt(this) / AnimalVoice.Died(this) (FishAI).
/// The others come from the animals' own onHurt / onDeath / onFlee events.
/// </summary>
[DisallowMultipleComponent]
public class AnimalVoice : MonoBehaviour
{
    public enum Species { None, Deer, Capybara, Crab, Frog, Fish, Bird, Crocodile, Leopard, Snake }

    /// <summary>Volume of every animal sound.</summary>
    public static float Volume = 1f;

    const string F = "Animals/";

    class Kind
    {
        public float volume = 1f, minDist = 2f, maxDist = 30f;
        public Vector2 idleEvery = new Vector2(8f, 20f);
        public string[] idle, flee, hurt, death, attack;
        public float deathPitch = 1f;
        public string moveLoop, huntLoop;
        public float loopVolume = 0.8f;
    }

    static readonly Dictionary<Species, Kind> Kinds = new Dictionary<Species, Kind>
    {
        { Species.Deer, new Kind { minDist = 2f, maxDist = 30f, idleEvery = new Vector2(8f, 22f),
            idle = new[] { "Deer/Bark", "Deer/Silly" }, flee = new[] { "Deer/Cry", "Deer/Silly" },
            hurt = new[] { "Deer/Cry" }, death = new[] { "Deer/Cry" }, deathPitch = 0.6f } },
        { Species.Capybara, new Kind { volume = 0.8f, minDist = 1.5f, maxDist = 18f, idleEvery = new Vector2(10f, 25f),
            idle = new[] { "Capybara/Idle" } } },
        { Species.Crab, new Kind { minDist = 1.5f, maxDist = 14f, hurt = new[] { "Crab/Hurt" }, death = new[] { "Crab/Hurt" },
            moveLoop = "Crab/Move", loopVolume = 1f } },   // louder walking (was 0.55, 0.8-10 m)
        { Species.Frog, new Kind { volume = 0.35f, minDist = 0.7f, maxDist = 12f, idleEvery = new Vector2(7f, 20f),
            idle = new[] { "Frog/Idle" }, hurt = new[] { "Frog/Hurt" }, death = new[] { "Frog/Hurt" } } },
        { Species.Fish, new Kind { volume = 0.8f, minDist = 1f, maxDist = 15f, hurt = new[] { "Fish/Hurt" }, death = new[] { "Fish/Hurt" } } },
        { Species.Bird, new Kind { volume = 0.9f, minDist = 2f, maxDist = 40f, flee = new[] { "Birds/FlyAway" } } },
        { Species.Crocodile, new Kind { minDist = 3f, maxDist = 40f, idleEvery = new Vector2(6f, 16f),
            idle = new[] { "Crocodile/Idle", "Crocodile/IdleShort" }, hurt = new[] { "Crocodile/Hurt" },
            attack = new[] { "Crocodile/Attack" }, death = new[] { "Crocodile/IdleShort" }, deathPitch = 0.62f } },
        { Species.Leopard, new Kind { minDist = 3f, maxDist = 40f, idleEvery = new Vector2(8f, 20f),
            idle = new[] { "Leopard/Idle" }, hurt = new[] { "Leopard/Hurt" }, attack = new[] { "Leopard/Attack" },
            death = new[] { "Leopard/Hurt" }, deathPitch = 0.75f, huntLoop = "Leopard/Chase", loopVolume = 0.75f } },
        { Species.Snake, new Kind { volume = 0.9f, minDist = 1f, maxDist = 18f, hurt = new[] { "Snake/Hurt" },
            attack = new[] { "Snake/Attack" }, death = new[] { "Snake/Hurt" } } },
    };

    // Snake: rattles are heard from this far past its Alert Range (metres), not closer, not further
    const float RattleFrom = 0.8f, RattleTo = 6f;
    static float lastBirdTakeOff = -10f;

    public Species species;
    Kind kind;
    AudioSource voice, fx, loop;
    float nextIdle, loopTarget, loopVol;
    bool hunting, dead;
    Vector3 lastPos;
    float moveSpeed;

    // the animal's AI
    PreyAI prey; SnakeAI snake; FishAI fish; PerchedBirdAI bird; AlligatorAI croc; LeopardAI leopard;
    SnakeAI.State snakeState;
    float lastHiss = -10f, nextRattle, lastHurt = -10f;

    // ------------------------------------------------------------------ hooks (called by the AI scripts)

    public static void Flee(Component ai) { var v = Of(ai); if (v != null) v.OnFlee(); }
    public static void Hunting(Component ai, bool on) { var v = Of(ai); if (v != null) v.hunting = on && !v.dead; }
    public static void Attack(Component ai) { var v = Of(ai); if (v != null) v.OnAttack(); }
    public static void Hurt(Component ai) { var v = Of(ai); if (v != null) v.OnHurt(); }
    public static void Died(Component ai) { var v = Of(ai); if (v != null) v.OnDeath(); }

    /// <summary>The voice of this animal (added if it has none yet).</summary>
    public static AnimalVoice Of(Component ai)
    {
        if (ai == null || !Application.isPlaying) return null;
        if (ai.TryGetComponent(out AnimalVoice v)) return v;
        Species s = SpeciesOf(ai);
        if (s == Species.None) return null;
        v = ai.gameObject.AddComponent<AnimalVoice>();
        v.species = s;
        return v;
    }

    // ------------------------------------------------------------------ boot

    static bool hooked;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        AttachAll();
        if (hooked) return;
        hooked = true;
        SceneManager.sceneLoaded += (s, m) => { if (Application.isPlaying) AttachAll(); };
    }

    static void AttachAll()
    {
        foreach (var a in Object.FindObjectsByType<PreyAI>(FindObjectsInactive.Include)) Of(a);
        foreach (var a in Object.FindObjectsByType<SnakeAI>(FindObjectsInactive.Include)) Of(a);
        foreach (var a in Object.FindObjectsByType<FishAI>(FindObjectsInactive.Include)) Of(a);
        foreach (var a in Object.FindObjectsByType<PerchedBirdAI>(FindObjectsInactive.Include)) Of(a);
        foreach (var a in Object.FindObjectsByType<AlligatorAI>(FindObjectsInactive.Include)) Of(a);
        foreach (var a in Object.FindObjectsByType<LeopardAI>(FindObjectsInactive.Include)) Of(a);
    }

    static Species SpeciesOf(Component ai)
    {
        switch (ai)
        {
            case SnakeAI _: return Species.Snake;
            case FishAI _: return Species.Fish;
            case PerchedBirdAI _: return Species.Bird;
            case AlligatorAI _: return Species.Crocodile;
            case LeopardAI _: return Species.Leopard;
            case PreyAI p:
                foreach (Transform t in p.GetComponentsInChildren<Transform>(true))
                {
                    string n = t.name.ToLowerInvariant();
                    if (n.Contains("capybara")) return Species.Capybara;
                    if (n.Contains("deer")) return Species.Deer;
                    if (n.Contains("frog")) return Species.Frog;
                    if (n.Contains("crab")) return Species.Crab;
                }
                return p.hops ? Species.Frog : p.sideways ? Species.Crab : Species.None;
        }
        return Species.None;
    }

    // ------------------------------------------------------------------ setup

    void Awake()
    {
        prey = GetComponent<PreyAI>(); snake = GetComponent<SnakeAI>(); fish = GetComponent<FishAI>();
        bird = GetComponent<PerchedBirdAI>(); croc = GetComponent<AlligatorAI>(); leopard = GetComponent<LeopardAI>();
    }

    void Start()
    {
        if (species == Species.None)
            foreach (Component ai in new Component[] { prey, snake, fish, bird, croc, leopard })
                if (ai != null) { species = SpeciesOf(ai); break; }
        if (!Kinds.TryGetValue(species, out kind)) { enabled = false; return; }

        voice = MakeSource(kind.maxDist);
        fx = MakeSource(kind.maxDist);
        if (kind.moveLoop != null || kind.huntLoop != null)
        {
            loop = MakeSource(kind.maxDist);
            loop.loop = true;
            loop.clip = SoundBank.Pick(F + (kind.moveLoop ?? kind.huntLoop));
            loop.volume = 0f;
        }

        // hurt / death / flee from the animal's own events
        if (prey != null) { prey.onHurt.AddListener(HurtEvent); prey.onDeath.AddListener(OnDeath); }
        if (snake != null) { snake.onHurt.AddListener(HurtEvent); snake.onDeath.AddListener(OnDeath); snakeState = snake.CurrentState; }
        if (bird != null) { bird.onHurt.AddListener(HurtEvent); bird.onDeath.AddListener(OnDeath); bird.onFlee.AddListener(OnFlee); }
        if (croc != null) { croc.onHurt.AddListener(HurtEvent); croc.onDeath.AddListener(OnDeath); }
        if (leopard != null) { leopard.onHurt.AddListener(HurtEvent); leopard.onDeath.AddListener(OnDeath); }

        lastPos = transform.position;
        nextIdle = Time.time + Random.Range(1f, kind.idleEvery.y);   // not all at once at the start
        nextRattle = Time.time + Random.Range(0.5f, 3f);
    }

    AudioSource MakeSource(float maxDist)
    {
        var a = gameObject.AddComponent<AudioSource>();
        a.playOnAwake = false;
        a.spatialBlend = 1f;
        a.dopplerLevel = 0f;
        a.minDistance = kind.minDist;
        a.maxDistance = Mathf.Max(kind.minDist + 0.5f, maxDist);
        a.rolloffMode = AudioRolloffMode.Custom;
        a.SetCustomCurve(AudioSourceCurveType.CustomRolloff, Sfx.Rolloff(a.minDistance / a.maxDistance));
        return a;
    }

    float Health => prey != null ? prey.health : snake != null ? snake.health : fish != null ? fish.health
                  : bird != null ? bird.health : croc != null ? croc.health : leopard != null ? leopard.health : 1f;

    float ListenerDistance()
    {
        var l = Camera.main;
        return l != null ? Vector3.Distance(l.transform.position, transform.position) : 0f;
    }

    bool InEarshot => ListenerDistance() < kind.maxDist;

    // ------------------------------------------------------------------ playing

    /// <summary>A random clip from one of these folders (each folder weighted by how many clips it has).</summary>
    static AudioClip PickFrom(string[] folders)
    {
        if (folders == null || folders.Length == 0) return null;
        int total = 0;
        foreach (string f in folders) total += SoundBank.Count(F + f);
        if (total == 0) return null;
        int k = Random.Range(0, total);
        foreach (string f in folders)
        {
            int n = SoundBank.Count(F + f);
            if (k < n) return SoundBank.Pick(F + f);
            k -= n;
        }
        return null;
    }

    /// <summary>Says something on the voice (cuts what it was saying).</summary>
    void Say(string[] folders, float vol = 1f, float pitch = 1f)
    {
        Say(PickFrom(folders), vol, pitch);
    }

    void Say(AudioClip clip, float vol = 1f, float pitch = 1f)
    {
        if (clip == null || voice == null) return;
        voice.Stop();
        voice.clip = clip;
        voice.volume = Mathf.Clamp01(kind.volume * vol * Volume * Sfx.MasterVolume);
        voice.pitch = pitch * Random.Range(0.95f, 1.05f);
        voice.Play();
    }

    /// <summary>On top of everything else (overlapping attacks).</summary>
    void Shot(string[] folders, float vol = 1f, float pitch = 1f)
    {
        AudioClip clip = PickFrom(folders);
        if (clip == null || fx == null) return;
        SoundControl.PlayOneShot(fx, clip, Mathf.Clamp01(kind.volume * vol * Volume * Sfx.MasterVolume), pitch * Random.Range(0.94f, 1.06f));
    }

    void HurtEvent()
    {
        if (Health > 0f) OnHurt(); // the killing blow plays the death sound instead
    }

    void OnHurt()
    {
        if (dead || kind == null) return;
        if (species == Species.Snake && Random.value < 0.5f)
        {
            Say(SoundBank.Pick(F + "Snake/Hiss"), 0.9f, 2.6f);   // the hiss, very fast: a pained hiss
            return;
        }
        Say(kind.hurt);
        lastHurt = Time.time;
        nextIdle = Mathf.Max(nextIdle, Time.time + 4f);
    }

    void OnDeath()
    {
        if (dead || kind == null) return;
        dead = true;
        hunting = false;
        if (species == Species.Snake) Shot(new[] { "Snake/Hiss" }, 0.6f, 2.2f);
        Say(kind.death, 1f, kind.deathPitch);
    }

    void OnFlee()
    {
        if (dead || kind == null || kind.flee == null) return;
        if (species == Species.Bird)
        {
            // a flock taking off together: one flapping sound, not ten
            if (Time.time - lastBirdTakeOff < 0.6f) return;
            lastBirdTakeOff = Time.time;
        }
        if (!InEarshot || Time.time - lastHurt < 1f) return;   // hit and running: the hurt cry is enough
        Say(kind.flee);
        nextIdle = Time.time + Random.Range(kind.idleEvery.x, kind.idleEvery.y);
    }

    void OnAttack()
    {
        if (dead || kind == null || kind.attack == null) return;
        Shot(kind.attack);
    }

    // ------------------------------------------------------------------ every frame

    void Update()
    {
        if (kind == null) return;
        float dt = Time.deltaTime;
        Vector3 p = transform.position;
        float step = dt > 0f ? Vector3.Distance(new Vector3(p.x, 0f, p.z), new Vector3(lastPos.x, 0f, lastPos.z)) / dt : 0f;
        moveSpeed = Mathf.Lerp(moveSpeed, step, 1f - Mathf.Exp(-8f * dt));
        lastPos = p;

        if (species == Species.Snake) { UpdateSnake(); return; }

        // idle sounds now and then while it is calm
        if (!dead && !hunting && kind.idle != null && Time.time >= nextIdle)
        {
            nextIdle = Time.time + Random.Range(kind.idleEvery.x, kind.idleEvery.y);
            if (!voice.isPlaying && InEarshot) Say(kind.idle);
        }

        // loops: crab scuttling while it moves, leopard hunting while it is after the player
        if (loop != null)
        {
            bool on = !dead && (kind.moveLoop != null ? moveSpeed > 0.08f : hunting);
            loopTarget = on ? kind.loopVolume : 0f;
            loopVol = Mathf.MoveTowards(loopVol, loopTarget, dt / (on ? 0.4f : 1.2f));
            loop.volume = loopVol * Volume * Sfx.MasterVolume;
            if (loopVol > 0.001f && !loop.isPlaying && InEarshot)
            {
                if (loop.clip != null) loop.time = Random.Range(0f, loop.clip.length * 0.9f);
                loop.Play();
            }
            else if (loopVol <= 0.001f && loop.isPlaying) loop.Stop();
        }
    }

    // The snake is a hidden ambush: no sound from far away. Rattles a little when the player is quite close,
    // goes quiet and hisses as it rears up (before it bites), strikes with a sound on every bite.
    void UpdateSnake()
    {
        if (snake == null || dead) return;
        SnakeAI.State s = snake.CurrentState;
        if (s != snakeState)
        {
            if (s == SnakeAI.State.Ready && Time.time - lastHiss > 2f) Hiss();
            if (s == SnakeAI.State.Strike)
            {
                if (Time.time - lastHiss > 3f) Hiss();   // never a bite without a warning hiss
                Shot(kind.attack);
            }
            snakeState = s;
        }

        float d = ListenerDistance();
        float near = snake.alertRange + RattleFrom, far = snake.alertRange + RattleTo;
        bool calm = s == SnakeAI.State.Idle || s == SnakeAI.State.Wander;
        bool rattling = voice.isPlaying && voice.clip != null && voice.clip.name.StartsWith("SnakeIdle");

        if (rattling && (!calm || d < near))
        {
            voice.volume = Mathf.MoveTowards(SoundControl.BaseVolume(voice), 0f, Time.deltaTime / 0.3f);   // quiet before it hisses
            if (voice.volume <= 0.001f) voice.Stop();
        }
        else if (!voice.isPlaying && calm && d >= near && d <= far && Time.time >= nextRattle)
        {
            Say(SoundBank.Pick(F + "Snake/Idle"), 0.7f);
            nextRattle = Time.time + voice.clip.length + Random.Range(2f, 6f);
        }
    }

    void Hiss()
    {
        lastHiss = Time.time;
        Say(SoundBank.Pick(F + "Snake/Hiss"));
    }
}
