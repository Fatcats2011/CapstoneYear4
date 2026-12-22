using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class Kickable : MonoBehaviour
{
    private Vector3 startPos;
    private Quaternion startRot;

    private Rigidbody rb;
    public Rigidbody Rb => rb;
    private Dissolver dissolve;

    private bool kicked;
    public bool Kicked => kicked;

    private float fadeTime = 1.0f;

    [Tooltip("Time after being kicked before respawning")]
    [SerializeField] private float respawnWaitTime = 10.0f;

    [Tooltip("Whether this kickable is frozen in place until kicked.")]
    [SerializeField] private bool frozenAtStart = false;

    private IEnumerator respawnCoroutine;
    private IEnumerator checkVelocityCoroutine;

    /// <summary>
    /// Stock Start. Gets references.
    /// </summary>
    private void Start()
    {
        startPos = transform.position;
        startRot = transform.rotation;
        dissolve = GetComponent<Dissolver>();

        rb = GetComponent<Rigidbody>();

        rb.constraints = RigidbodyConstraints.None;
        Hold(frozenAtStart);
    }

    /// <summary>
    /// Keeps it where it stands, or lets the physics have it. Held as kinematic: frozen by its constraints it never went to
    /// sleep, and the 160 gravestones and umbrellas of the map took 2.7 ms of every physics step
    /// </summary>
    private void Hold(bool held)
    {
        rb.isKinematic = held;
        if (!held)
            rb.WakeUp();
    }

    /// <summary>
    /// Whether a body gives way when it's hit: one the physics moves, or a prop that stands frozen until it's kicked.
    /// Anything else (scenery, things moved by a script) is a wall
    /// </summary>
    public static bool IsLoose(Rigidbody body)
    {
        return body != null && (!body.isKinematic || body.GetComponent<Kickable>() != null);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.tag == "Kickable" && other.GetComponent<Kickable>().Kicked && other.GetComponent<Kickable>().Rb.velocity.magnitude > 1)
        {
            GetKicked();
        }
    }

    /// <summary>
    /// Public method that can be called when kicked to start the process of fading and respawning.
    /// </summary>
    public void GetKicked(Collider sphereBody = null)
    {
        if (kicked || respawnCoroutine != null)
            return;
        Hold(false);

        StopRespawn();
        StartRespawn(sphereBody);
        StopCheckVelocity();
        StartCheckVelocity();

        kicked = true;
    }

    /// <summary>
    /// Waits a duration, fades out, waits for the fade to complete, respawns the object
    /// </summary>
    /// <returns>Boilerplate IEnumerator</returns>
    private IEnumerator Respawn(Collider sphereBody = null)
    {
        yield return new WaitForSeconds(respawnWaitTime);

        dissolve.DissolveOut(fadeTime);

        yield return new WaitForSeconds(fadeTime + 0.5f);

        transform.position = startPos;
        transform.rotation = startRot;
        rb.velocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;

        dissolve.DissolveIn(fadeTime);

        Hold(frozenAtStart);
        kicked = false;
        StopCheckVelocity();

        yield return new WaitForSeconds(fadeTime);

        StopRespawn();
    }

    private IEnumerator CheckVelocity()
    {
        while (true)
        {
            if (rb.velocity.magnitude < 1)
                kicked = false;

            yield return new WaitForSeconds(0.1f);
        }
    }

    private void StartRespawn(Collider sphereBody = null)
    {
        respawnCoroutine = Respawn(sphereBody);
        StartCoroutine(respawnCoroutine);
    }
    private void StopRespawn()
    {
        if (respawnCoroutine != null) 
        {
            StopCoroutine(respawnCoroutine);
            respawnCoroutine = null;
        }
    }

    private void StartCheckVelocity()
    {
        checkVelocityCoroutine = CheckVelocity();
        StartCoroutine(checkVelocityCoroutine);
    }
    private void StopCheckVelocity()
    {
        if (checkVelocityCoroutine != null)
        {
            StopCoroutine(checkVelocityCoroutine);
            checkVelocityCoroutine = null;
        }
    }
}
